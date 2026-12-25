using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Configuration
{
    public static class KanbanHttpClients
    {
        public const string CnGalApi = "";
        public const string Llm = ChatGptOptions.SectionName;

        public static IServiceCollection AddKanbanHttpClients(this IServiceCollection services)
        {
            // Tier 1: 默认无凭据站点客户端（仅 GET 允许 1 次弹性重试，严禁携带 LLM API 密钥）
            services.AddHttpClient(CnGalApi, client =>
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

            // Tier 3: LLM 推理与余额检查专用客户端（与 60s RabbitMQ RPC 预算对齐，严禁自动重试避免重复计费）
            services.AddHttpClient(Llm, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(55);
            });

            return services;
        }
    }
}
