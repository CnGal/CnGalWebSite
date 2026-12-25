using CnGalWebSite.Core.Configuration;
using CnGalWebSite.EventBus.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.EventBus.Services
{
    public sealed class EventBusRabbitMQ : IEventBus, IAsyncDisposable, IDisposable
    {
        private static readonly TimeSpan RpcTimeout = TimeSpan.FromSeconds(60);

        private readonly IOptions<RabbitMqOptions> _options;
        private readonly ILogger<EventBusRabbitMQ> _logger;
        private readonly SemaphoreSlim _connectionLock = new(1, 1);
        private readonly SemaphoreSlim _rpcClientLock = new(1, 1);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<byte[]>> _callbackMapper = new();
        private readonly ConcurrentBag<IChannel> _consumerChannels = new();
        private readonly RabbitMqChannelPool _publishChannelPool;
        // 保留近期已完成的消息 ID，断线后同一进程内的重复投递只补发确认。
        private readonly Queue<(string Queue, string Id)> _completed = new();
        private const int RecentMessageLimit = 128;

        private IConnection _connection;
        private IChannel _rpcReplyChannel;
        private string _replyQueueName;
        private int _disposed;

        public EventBusRabbitMQ(IOptions<RabbitMqOptions> options, ILogger<EventBusRabbitMQ> logger)
        {
            _options = options;
            _logger = logger;
            _publishChannelPool = new RabbitMqChannelPool(CreateChannelInternalAsync);
        }

        private async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            var existing = _connection;
            if (existing is { IsOpen: true })
            {
                return existing;
            }

            await _connectionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

                if (_connection != null)
                {
                    // 消费者拓扑归自动恢复连接所有。重连期间不能替换连接，否则原订阅会丢失。
                    if (!_connection.IsOpen)
                    {
                        throw new InvalidOperationException("RabbitMQ 连接正在恢复，请稍后重试");
                    }

                    return _connection;
                }

                _connection = await CreateConnectionAsync(true, cancellationToken).ConfigureAwait(false);
                return _connection;
            }
            finally
            {
                _connectionLock.Release();
            }
        }

        private Task<IConnection> CreateConnectionAsync(bool autoRecover, CancellationToken cancellationToken)
        {
            var settings = _options.GetOptional(RabbitMqOptions.SectionName);
            var factory = new ConnectionFactory
            {
                HostName = settings.HostName,
                Port = settings.Port,
                UserName = settings.UserName,
                Password = settings.Password,
                AutomaticRecoveryEnabled = autoRecover,
                TopologyRecoveryEnabled = autoRecover,
            };
            return factory.CreateConnectionAsync(cancellationToken);
        }

        private async Task<IChannel> CreateChannelInternalAsync(CancellationToken cancellationToken)
        {
            var connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
            return await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        public async Task SendMessageAsync<T>(string queue, T message, CancellationToken cancellationToken = default)
        {
            var channel = await _publishChannelPool.RentAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await channel.QueueDeclareAsync(
                    queue: queue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                var body = SerializePayload(message);
                var props = new BasicProperties
                {
                    Persistent = true,
                    MessageId = Guid.NewGuid().ToString("N"),
                    ContentType = "application/json",
                };

                await channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: queue,
                    mandatory: false,
                    basicProperties: props,
                    body: body,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await _publishChannelPool.ReturnAsync(channel).ConfigureAwait(false);
            }
        }

        public Task SubscribeMessagesAsync<T>(string queue, Func<T, Task> handler, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(handler);
            return RegisterConsumerAsync(channel => SubscribeOnChannelAsync(channel, queue, handler, cancellationToken), cancellationToken);
        }

        // 专用连接只由外层循环恢复。共享连接仍由客户端恢复，避免同时恢复出两个消费者。
        public async Task ConsumeMessagesAsync<T>(string queue, Func<T, Task> handler, Action<bool> setConnected, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            await using var connection = await CreateConnectionAsync(false, cancellationToken).ConfigureAwait(false);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            await ConsumeOnChannelAsync(channel, queue, handler, setConnected, cancellationToken).ConfigureAwait(false);
        }

        internal async Task ConsumeOnChannelAsync<T>(IChannel channel, string queue, Func<T, Task> handler, Action<bool> setConnected, CancellationToken cancellationToken)
        {
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.RegisteredAsync += (_, _) =>
            {
                setConnected(channel.IsOpen);
                return Task.CompletedTask;
            };
            channel.ChannelShutdownAsync += (_, reason) =>
            {
                setConnected(false);
                if (!cancellationToken.IsCancellationRequested)
                    _logger.LogWarning("队列 {Queue} 消费通道关闭：{Reason}", queue, reason.ReplyText);
                return Task.CompletedTask;
            };
            // 消费者的通知与投递按顺序派发，等当前任务退出后再允许重新订阅。
            consumer.ShutdownAsync += (_, _) => { stopped.TrySetResult(); return Task.CompletedTask; };
            consumer.UnregisteredAsync += (_, _) => { stopped.TrySetResult(); return Task.CompletedTask; };
            try
            {
                await SubscribeOnChannelAsync(channel, queue, handler, cancellationToken, consumer, stopped).ConfigureAwait(false);
                await stopped.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                setConnected(false);
            }
        }

        private async Task RegisterConsumerAsync(Func<IChannel, Task> subscribe, CancellationToken cancellationToken)
        {
            var channel = await CreateChannelInternalAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await subscribe(channel).ConfigureAwait(false);
                _consumerChannels.Add(channel);
            }
            catch
            {
                await channel.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private bool IsCompleted(string queue, string id)
        {
            lock (_completed) return _completed.Contains((queue, id));
        }

        private void RememberCompleted(string queue, string id)
        {
            lock (_completed)
            {
                if (_completed.Count >= RecentMessageLimit) _completed.Dequeue();
                _completed.Enqueue((queue, id));
            }
        }

        private async Task SubscribeOnChannelAsync<T>(IChannel channel, string queue, Func<T, Task> handler, CancellationToken cancellationToken,
            AsyncEventingBasicConsumer consumer = null, TaskCompletionSource stopped = null)
        {
            await channel.QueueDeclareAsync(
                queue: queue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cancellationToken).ConfigureAwait(false);

            consumer ??= new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, ea) =>
            {
                T obj;
                try
                {
                    obj = DeserializePayload<T>(ea.Body.Span);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "反序列化队列 {Queue} 消息失败，已丢弃无效消息", queue);
                    if (!await SafeBasicNackAsync(channel, ea.DeliveryTag, requeue: false).ConfigureAwait(false))
                        stopped?.TrySetResult();
                    return;
                }

                try
                {
                    var id = stopped == null ? null : ea.BasicProperties.MessageId;
                    if (string.IsNullOrEmpty(id) || !ea.Redelivered || !IsCompleted(queue, id))
                    {
                        await handler(obj).ConfigureAwait(false);
                        if (!string.IsNullOrEmpty(id)) RememberCompleted(queue, id);
                    }
                    if (!await SafeBasicAckAsync(channel, ea.DeliveryTag).ConfigureAwait(false))
                        stopped?.TrySetResult();
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // 停机时保持未确认，由 broker 在通道关闭后重新入队。
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "处理队列 {Queue} 消息失败", queue);
                    if (!await SafeBasicNackAsync(channel, ea.DeliveryTag, requeue: false).ConfigureAwait(false))
                        stopped?.TrySetResult();
                }
            };

            await channel.BasicConsumeAsync(
                queue: queue,
                autoAck: false,
                consumer: consumer,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 创建 RPC 服务端（每个队列独占独立 IChannel，彻底隔离并发与嵌套 RPC 调用）
        /// </summary>
        public Task CreateRpcServerAsync<TInput, TOutput>(string queue, Func<TInput, Task<TOutput>> handler, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(handler);
            return RegisterConsumerAsync(channel => StartRpcServerAsync(channel, queue, handler, cancellationToken), cancellationToken);
        }

        private async Task StartRpcServerAsync<TInput, TOutput>(IChannel channel, string queue, Func<TInput, Task<TOutput>> handler, CancellationToken cancellationToken)
        {
            // 保持与现网 RPC 队列属性完全一致（durable: false），防止滚动升级触发 406 PRECONDITION_FAILED
            await channel.QueueDeclareAsync(
                queue: queue,
                durable: false,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cancellationToken).ConfigureAwait(false);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, ea) =>
            {
                TOutput response = default;
                var props = ea.BasicProperties;

                try
                {
                    var input = DeserializePayload<TInput>(ea.Body.Span);
                    response = await handler(input).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "调用 RPC 队列 {Queue} 处理方法失败", queue);
                }
                finally
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(props?.ReplyTo) && channel.IsOpen)
                        {
                            var replyProps = new BasicProperties
                            {
                                CorrelationId = props.CorrelationId,
                                ContentType = "application/json",
                            };
                            var responseBytes = SerializePayload(response);
                            await channel.BasicPublishAsync(
                                exchange: string.Empty,
                                routingKey: props.ReplyTo,
                                mandatory: false,
                                basicProperties: replyProps,
                                body: responseBytes).ConfigureAwait(false);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "回传 RPC 队列 {Queue} 结果失败", queue);
                    }
                    finally
                    {
                        await SafeBasicAckAsync(channel, ea.DeliveryTag).ConfigureAwait(false);
                    }
                }
            };

            await channel.BasicConsumeAsync(
                queue: queue,
                autoAck: false,
                consumer: consumer,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 幂等、线程安全地初始化 RPC 客户端专用回复队列（临时独占自动删除，避免宕机遗留孤儿持久化队列）。
        /// </summary>
        public async Task InitRpcClientAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            if (IsRpcClientReady())
            {
                return;
            }

            await _rpcClientLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

                if (IsRpcClientReady())
                {
                    return;
                }

                var connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
                if (_rpcReplyChannel != null)
                {
                    try
                    {
                        await _rpcReplyChannel.DisposeAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        // 忽略旧断连通道释放异常
                    }

                    _rpcReplyChannel = null;
                    _replyQueueName = null;
                }

                var replyChannel = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                try
                {
                    await StartReplyConsumerAsync(replyChannel, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    await replyChannel.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }
            finally
            {
                _rpcClientLock.Release();
            }
        }

        private bool IsRpcClientReady() =>
            _connection is { IsOpen: true } && _rpcReplyChannel is { IsOpen: true }
            && !string.IsNullOrWhiteSpace(_replyQueueName);

        private async Task StartReplyConsumerAsync(IChannel replyChannel, CancellationToken cancellationToken)
        {
            var declareResult = await replyChannel.QueueDeclareAsync(
                queue: $"reply-queue-rpc.client-{Guid.NewGuid():N}",
                durable: false,
                exclusive: true,
                autoDelete: true,
                arguments: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            var consumer = new AsyncEventingBasicConsumer(replyChannel);
            consumer.ReceivedAsync += (_, ea) =>
            {
                var correlationId = ea.BasicProperties?.CorrelationId;
                if (!string.IsNullOrEmpty(correlationId) && _callbackMapper.TryRemove(correlationId, out var tcs))
                {
                    tcs.TrySetResult(ea.Body.ToArray());
                }

                return Task.CompletedTask;
            };

            await replyChannel.BasicConsumeAsync(
                queue: declareResult.QueueName,
                autoAck: true,
                consumer: consumer,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            _rpcReplyChannel = replyChannel;
            _replyQueueName = declareResult.QueueName;
        }

        public async Task<TOutput> CallRpcAsync<TInput, TOutput>(string queue, TInput input, CancellationToken cancellationToken = default)
        {
            await InitRpcClientAsync(cancellationToken).ConfigureAwait(false);

            var replyQueue = _replyQueueName;
            var correlationId = Guid.NewGuid().ToString("N");
            var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            _callbackMapper[correlationId] = tcs;

            using var cancellationRegistration = cancellationToken.Register(static state =>
            {
                var (mapper, id, source) = ((ConcurrentDictionary<string, TaskCompletionSource<byte[]>>, string, TaskCompletionSource<byte[]>))state;
                mapper.TryRemove(id, out _);
                source.TrySetCanceled();
            }, (_callbackMapper, correlationId, tcs));

            try
            {
                var props = new BasicProperties
                {
                    CorrelationId = correlationId,
                    ReplyTo = replyQueue,
                    Expiration = ((int)RpcTimeout.TotalMilliseconds).ToString(),
                    ContentType = "application/json",
                };
                var messageBytes = SerializePayload(input);

                var channel = await _publishChannelPool.RentAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await channel.BasicPublishAsync(
                        exchange: string.Empty,
                        routingKey: queue,
                        mandatory: false,
                        basicProperties: props,
                        body: messageBytes,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    await _publishChannelPool.ReturnAsync(channel).ConfigureAwait(false);
                }

                var responseBytes = await tcs.Task.WaitAsync(RpcTimeout, cancellationToken).ConfigureAwait(false);
                return DeserializePayload<TOutput>(responseBytes);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException("RPC调用超时（60秒）");
            }
            finally
            {
                _callbackMapper.TryRemove(correlationId, out _);
            }
        }

        internal static byte[] SerializePayload<T>(T payload)
        {
            var json = JsonSerializer.Serialize(payload);
            return Encoding.UTF8.GetBytes(json);
        }

        internal static T DeserializePayload<T>(ReadOnlySpan<byte> payload)
        {
            return JsonSerializer.Deserialize<T>(payload);
        }

        private async Task<bool> SafeBasicAckAsync(IChannel channel, ulong deliveryTag)
        {
            try
            {
                if (channel.IsOpen)
                {
                    await channel.BasicAckAsync(deliveryTag: deliveryTag, multiple: false).ConfigureAwait(false);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "确认 RabbitMQ 消息失败 (deliveryTag={DeliveryTag})", deliveryTag);
            }
            return false;
        }

        private async Task<bool> SafeBasicNackAsync(IChannel channel, ulong deliveryTag, bool requeue)
        {
            try
            {
                if (channel.IsOpen)
                {
                    await channel.BasicNackAsync(deliveryTag: deliveryTag, multiple: false, requeue: requeue).ConfigureAwait(false);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "拒绝 RabbitMQ 消息失败 (deliveryTag={DeliveryTag})", deliveryTag);
            }
            return false;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            foreach (var pair in _callbackMapper)
            {
                if (_callbackMapper.TryRemove(pair.Key, out var tcs))
                {
                    tcs.TrySetCanceled();
                }
            }

            // 严格先释放所有 Channel，最后释放 Connection
            if (_rpcReplyChannel != null)
            {
                try
                {
                    await _rpcReplyChannel.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "关闭 RPC 回复通道时发生异常");
                }

                _rpcReplyChannel = null;
                _replyQueueName = null;
            }

            while (_consumerChannels.TryTake(out var consumerChannel))
            {
                try
                {
                    await consumerChannel.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "关闭消费者通道时发生异常");
                }
            }

            await _publishChannelPool.DisposeAsync().ConfigureAwait(false);

            if (_connection != null)
            {
                try
                {
                    await _connection.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "关闭 RabbitMQ 连接时发生异常");
                }

                _connection = null;
            }

            _connectionLock.Dispose();
            _rpcClientLock.Dispose();
        }

        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
