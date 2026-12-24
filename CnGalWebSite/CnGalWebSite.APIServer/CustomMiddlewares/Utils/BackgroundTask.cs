using CnGalWebSite.APIServer.Application.Tasks;
using CnGalWebSite.APIServer.Application.TimedTasks;
using CnGalWebSite.EventBus.Models;
using CnGalWebSite.EventBus.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Application.BackgroundTasks
{
    public class BackgroundTask : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;

        public BackgroundTask(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var scope = _serviceProvider.CreateScope();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<BackgroundTask>>();
            var backgroundTaskService = scope.ServiceProvider.GetRequiredService<IBackgroundTaskService>();
            var channel = Channel.CreateUnbounded<RunTimedTaskModel>(new UnboundedChannelOptions
            {
                SingleReader = true
            });

            try
            {
                logger.LogInformation("启动后台任务");

                var eventBusService = scope.ServiceProvider.GetRequiredService<IEventBusService>();
                await InitializeEventBusWithRetryAsync(eventBusService, channel, logger, stoppingToken);

                backgroundTaskService.Runing();

                await foreach (var model in channel.Reader.ReadAllAsync(stoppingToken))
                {
                    backgroundTaskService.Runing();
                    try
                    {
                        await using var taskScope = _serviceProvider.CreateAsyncScope();
                        var taskService = taskScope.ServiceProvider.GetRequiredService<ITimedTaskService>();
                        await taskService.RunTimedTask(model);
                    }
                    catch (ConfigurationException ex)
                    {
                        logger.LogWarning("Skipping task due to configuration: {Section}", ex.Section);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogError(ex, "执行后台定时任务失败：{Type}", model?.Type);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                logger.LogError(ex, "后台任务异常");
                backgroundTaskService.Fail();
            }
        }

        private static async Task InitializeEventBusWithRetryAsync(
            IEventBusService eventBusService,
            Channel<RunTimedTaskModel> channel,
            ILogger logger,
            CancellationToken stoppingToken)
        {
            var delaySeconds = 5;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // 定时任务消费（写入 Channel 成功后再由 EventBus ACK）
                    await eventBusService.RecieveRunTimedTaskAsync(
                        async model => await channel.Writer.WriteAsync(model, stoppingToken),
                        stoppingToken);

                    // RPC 远程过程调用客户端
                    await eventBusService.InitRpcClientAsync(stoppingToken);
                    logger.LogInformation("Event bus enabled for background tasks");
                    return;
                }
                catch (ConfigurationException ex)
                {
                    logger.LogWarning(ex,
                        "Event bus disabled due to configuration error in section {Section}; timed-task consumer and RPC client were not initialized",
                        ex.Section);
                    return;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "初始化 RabbitMQ 事件总线失败，将在 {DelaySeconds} 秒后重试", delaySeconds);
                    await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);
                    delaySeconds = Math.Min(delaySeconds * 2, 30);
                }
            }
        }
    }
}
