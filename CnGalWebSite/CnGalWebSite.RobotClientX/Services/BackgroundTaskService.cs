using CnGalWebSite.EventBus.Services;
using CnGalWebSite.RobotClientX.Services.QQClients;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.RobotClientX.Services
{
    public class BackgroundTaskService : BackgroundService
    {
        public IServiceProvider Services { get; }
        private readonly IHostApplicationLifetime _applicationLifetime;

        public BackgroundTaskService(IServiceProvider services, IHostApplicationLifetime applicationLifetime)
        {
            Services = services;
            _applicationLifetime = applicationLifetime;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var scope = Services.CreateScope();
            var provider = scope.ServiceProvider;
            var logger = provider.GetRequiredService<ILogger<BackgroundTaskService>>();
            var eventBusService = provider.GetRequiredService<IEventBusService>();
            try
            {
                logger.LogInformation("启动后台任务");

                var qqClientService = provider.GetRequiredService<IQQClientService>();
                await qqClientService.Init();

                // 初始化 RPC 客户端
                await eventBusService.InitRpcClientAsync(stoppingToken);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "后台任务异常");
                _applicationLifetime.StopApplication();
            }
        }
    }
}
