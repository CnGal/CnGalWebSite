using CnGalWebSite.APIServer.Application.Tasks;
using CnGalWebSite.APIServer.Application.TimedTasks;
using CnGalWebSite.EventBus.Models;
using CnGalWebSite.EventBus.Services;
using CnGalWebSite.TimedTask.Models.DataModels;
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

                try
                {
                    var eventBusService = scope.ServiceProvider.GetRequiredService<IEventBusService>();
                    // 定时任务
                    eventBusService.RecieveRunTimedTask(model => channel.Writer.TryWrite(model));

                    // RPC远程过程调用 客户端
                    eventBusService.InitRpcClient();
                    logger.LogInformation("Event bus enabled for background tasks");
                }
                catch (ConfigurationException ex)
                {
                    logger.LogWarning(ex,
                        "Event bus disabled due to configuration error in section {Section}; timed-task consumer and RPC client were not initialized",
                        ex.Section);
                }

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
    }
}
