using CnGalWebSite.APIServer.Application.Tasks;
using CnGalWebSite.APIServer.Application.TimedTasks;
using CnGalWebSite.EventBus.Models;
using CnGalWebSite.EventBus.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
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
            var eventBus = scope.ServiceProvider.GetRequiredService<IEventBusService>();

            async Task HandleTaskAsync(RunTimedTaskModel model)
            {
                stoppingToken.ThrowIfCancellationRequested();
                await using var taskScope = _serviceProvider.CreateAsyncScope();
                var taskService = taskScope.ServiceProvider.GetRequiredService<ITimedTaskService>();
                // RabbitMQ 预取数为 1，执行完成后才返回并确认消息。
                await taskService.RunTimedTask(model);
            }

            // RPC 客户端由 CallRpcAsync 按需初始化，不应阻塞消费或导致重复订阅。
            var delaySeconds = 5;
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        await eventBus.RecieveRunTimedTaskAsync(HandleTaskAsync, stoppingToken);
                        break;
                    }
                    catch (ConfigurationException ex)
                    {
                        logger.LogWarning(ex, "定时任务未启用，请检查配置 {Section}", ex.Section);
                        return;
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "订阅定时任务失败，将在 {DelaySeconds} 秒后重试", delaySeconds);
                        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);
                        delaySeconds = Math.Min(delaySeconds * 2, 30);
                    }
                }

                stoppingToken.ThrowIfCancellationRequested();
                backgroundTaskService.Runing();
                logger.LogInformation("定时任务订阅成功");
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            finally
            {
                backgroundTaskService.Fail();
            }
        }
    }
}
