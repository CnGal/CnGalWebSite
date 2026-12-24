using CnGalWebSite.TimedTask.DataReositories;
using CnGalWebSite.TimedTask.Models.DataModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.TimedTask.Services
{
    public class BackgroundTask : BackgroundService
    {
        public IServiceProvider Services { get; }
        private readonly ILogger<BackgroundTask> _logger;
        private readonly TimeProvider _timeProvider;

        public BackgroundTask(IServiceProvider services, ILogger<BackgroundTask> logger, TimeProvider timeProvider)
        {
            Services = services;
            _logger = logger;
            _timeProvider = timeProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // 每次调度创建独立 Scope，避免 DbContext 跟踪状态随进程生命周期无限增长
                    await using var scope = Services.CreateAsyncScope();
                    var timedTaskRepository = scope.ServiceProvider.GetRequiredService<IRepository<TimedTaskModel, int>>();
                    var timedTaskService = scope.ServiceProvider.GetRequiredService<ITimedTaskService>();

                    var taskList = await timedTaskRepository.GetAllListAsync(s => s.IsRuning == false && s.IsPause == false);
                    var now = _timeProvider.GetUtcNow().UtcDateTime;

                    foreach (var item in taskList)
                    {
                        stoppingToken.ThrowIfCancellationRequested();
                        switch (item.ExecuteType)
                        {
                            case TimedTaskExecuteType.IntervalTime:
                                if (item.LastExecutedTime != null && item.LastExecutedTime.Value.AddMinutes(item.IntervalTime) > now)
                                {
                                    continue;
                                }
                                break;
                            case TimedTaskExecuteType.EveryDay:
                                if (item.LastExecutedTime != null && item.LastExecutedTime.Value.Date >= now.Date)
                                {
                                    continue;
                                }
                                else if (item.EveryTime != null && item.EveryTime.Value.TimeOfDay > now.TimeOfDay)
                                {
                                    continue;
                                }
                                break;
                        }

                        await timedTaskService.RunTimedTask(item);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "定时任务轮询调度异常");
                }

                // LastExecutedTime 在发送完成后记录，固定时钟的下一次跳动可能早于到期时间。
                await Task.Delay(TimeSpan.FromMinutes(1), _timeProvider, stoppingToken);
            }
        }
    }
}
