using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Configuration
{
    /// <summary>
    /// APIServer 3 级命名 HttpClient 策略注册：
    /// Tier 1 (externalRead): 仅对安全 GET 开启弹性重试与熔断；
    /// Tier 3 (llm / drawingBedUpload / backupArchive): 长耗时或非幂等操作，禁止盲目重试。
    /// </summary>
    public static class ApiHttpClients
    {
        public const string ExternalRead = "externalRead";
        public const string Llm = "llm";
        public const string DrawingBedUpload = "drawingBedUpload";
        public const string BackupArchive = "backupArchive";

        public static IServiceCollection AddApiHttpClients(this IServiceCollection services)
        {
            services.AddHttpClient();

            services.AddHttpClient(ExternalRead, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 1;
                options.Retry.UseJitter = true;
                var shouldRetry = options.Retry.ShouldHandle;
                options.Retry.ShouldHandle = args => args.Context.GetRequestMessage()?.Method == HttpMethod.Get
                    ? shouldRetry(args)
                    : ValueTask.FromResult(false);
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(12);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
                options.CircuitBreaker.MinimumThroughput = 10;
                options.CircuitBreaker.FailureRatio = 0.5;
            }).SelectPipelineByAuthority();

            services.AddHttpClient(Llm, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(55);
            });

            services.AddHttpClient(DrawingBedUpload, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(120);
            });

            services.AddHttpClient(BackupArchive, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(90);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // BaseAddress 已指定中转；重定向由备份服务限制目标并重新经过中转。
                UseProxy = false,
                UseCookies = false,
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(10)
            });

            return services;
        }
    }
}
