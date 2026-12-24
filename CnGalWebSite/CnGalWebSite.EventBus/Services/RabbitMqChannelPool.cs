#nullable enable
using RabbitMQ.Client;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.EventBus.Services
{
    /// <summary>
    /// 面向 RabbitMQ.Client 7.x 的纯异步有界 IChannel 池。
    /// 避免 ObjectPool 同步回调引发 sync-over-async，同时保证每个并发发布/RPC 请求独占单一 IChannel。
    /// </summary>
    internal sealed class RabbitMqChannelPool : IAsyncDisposable
    {
        private readonly Func<CancellationToken, Task<IChannel>> _channelFactory;
        private readonly int _maxRetained;
        private readonly ConcurrentQueue<IChannel> _pool = new();
        private int _retainedCount;
        private int _disposed;

        public RabbitMqChannelPool(Func<CancellationToken, Task<IChannel>> channelFactory, int maxRetained = 16)
        {
            _channelFactory = channelFactory ?? throw new ArgumentNullException(nameof(channelFactory));
            _maxRetained = Math.Max(1, maxRetained);
        }

        public int RetainedCount => Volatile.Read(ref _retainedCount);

        public async Task<IChannel> RentAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            while (_pool.TryDequeue(out var channel))
            {
                Interlocked.Decrement(ref _retainedCount);
                if (channel.IsOpen)
                {
                    return channel;
                }

                await DisposeChannelSafelyAsync(channel).ConfigureAwait(false);
            }

            return await _channelFactory(cancellationToken).ConfigureAwait(false);
        }

        public async ValueTask ReturnAsync(IChannel? channel)
        {
            if (channel == null)
            {
                return;
            }

            if (Volatile.Read(ref _disposed) != 0 || !channel.IsOpen)
            {
                await DisposeChannelSafelyAsync(channel).ConfigureAwait(false);
                return;
            }

            if (Interlocked.Increment(ref _retainedCount) <= _maxRetained)
            {
                _pool.Enqueue(channel);
                return;
            }

            Interlocked.Decrement(ref _retainedCount);
            await DisposeChannelSafelyAsync(channel).ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            while (_pool.TryDequeue(out var channel))
            {
                Interlocked.Decrement(ref _retainedCount);
                await DisposeChannelSafelyAsync(channel).ConfigureAwait(false);
            }
        }

        private static async ValueTask DisposeChannelSafelyAsync(IChannel channel)
        {
            try
            {
                await channel.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // 通道已断连或已释放时忽略清理异常
            }
        }
    }
}
