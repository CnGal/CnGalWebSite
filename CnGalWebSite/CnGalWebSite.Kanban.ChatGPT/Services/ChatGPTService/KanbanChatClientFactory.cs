using CnGalWebSite.Kanban.ChatGPT.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;
using System;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService
{
    public interface IKanbanChatClientFactory
    {
        IChatClient CreateChatClient(string? modelOverride = null);
    }

    internal static class DeepSeekUsageTracker
    {
        private static readonly AsyncLocal<long?> LastCacheHit = new();

        public static long? LastCacheHitTokens
        {
            get => LastCacheHit.Value;
            set => LastCacheHit.Value = value;
        }
    }

    /// <summary>
    /// 封装 OpenAI SDK 兼容层：统一 Endpoint 拼接、DeepSeek 扩展参数控制以及自定义缓存命中字段提取。
    /// </summary>
    internal sealed class DeepSeekCompatibilityPolicy : PipelinePolicy
    {
        public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
        {
            ProcessNext(message, pipeline, currentIndex);
            CaptureCacheHitTokens(message.Response);
        }

        public override async ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
        {
            await ProcessNextAsync(message, pipeline, currentIndex).ConfigureAwait(false);
            CaptureCacheHitTokens(message.Response);
        }

        internal static void CaptureCacheHitTokens(PipelineResponse? response)
        {
            if (response == null || response.Status is < 200 or >= 300)
            {
                return;
            }

            try
            {
                var content = response.Content;
                if (content == null || content.ToMemory().IsEmpty)
                {
                    return;
                }

                using var doc = JsonDocument.Parse(content.ToMemory());
                if (doc.RootElement.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
                {
                    if (usage.TryGetProperty("prompt_cache_hit_tokens", out var hit) && hit.TryGetInt64(out var hitValue))
                    {
                        DeepSeekUsageTracker.LastCacheHitTokens = hitValue;
                        return;
                    }

                    if (usage.TryGetProperty("prompt_tokens_details", out var details)
                        && details.ValueKind == JsonValueKind.Object
                        && details.TryGetProperty("cached_tokens", out var cached)
                        && cached.TryGetInt64(out var cachedValue))
                    {
                        DeepSeekUsageTracker.LastCacheHitTokens = cachedValue;
                    }
                }
            }
            catch
            {
                // 响应体解析失败不影响主流程
            }
        }

        internal static Uri BuildV1Endpoint(string baseAddress)
        {
            var trimmed = (baseAddress ?? string.Empty).Trim().TrimEnd('/');
            if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                return new Uri(trimmed);
            }

            return new Uri($"{trimmed}/v1");
        }

        internal static bool IsDeepSeekModel(string? model) =>
            !string.IsNullOrWhiteSpace(model) && model.Contains("deepseek", StringComparison.OrdinalIgnoreCase);

        internal static ChatOptions CreateChatOptions(string model, float? deepSeekTemperature = 1.3f, IList<AITool>? tools = null)
        {
            var options = new ChatOptions
            {
                ModelId = model,
                Tools = tools is { Count: > 0 } ? tools : null,
            };

            if (IsDeepSeekModel(model))
            {
                options.Temperature = deepSeekTemperature;
                options.Reasoning = new ReasoningOptions
                {
                    Effort = ReasoningEffort.None,
                };
            }

            return options;
        }
    }

    public sealed class KanbanChatClientFactory : IKanbanChatClientFactory
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ChatGptOptions _options;

        public KanbanChatClientFactory(IHttpClientFactory httpClientFactory, IOptions<ChatGptOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
        }

        public IChatClient CreateChatClient(string? modelOverride = null)
        {
            var model = string.IsNullOrWhiteSpace(modelOverride) ? _options.Model : modelOverride;
            var httpClient = _httpClientFactory.CreateClient(KanbanHttpClients.Llm);
            var clientOptions = new OpenAIClientOptions
            {
                Endpoint = DeepSeekCompatibilityPolicy.BuildV1Endpoint(_options.BaseAddress),
                Transport = new HttpClientPipelineTransport(httpClient),
                // 严禁 SDK 层隐式重试计费 LLM 请求，超时由命名 HttpClient (55s) 统一控制
                RetryPolicy = new ClientRetryPolicy(0),
                NetworkTimeout = Timeout.InfiniteTimeSpan,
            };
            clientOptions.AddPolicy(new DeepSeekCompatibilityPolicy(), PipelinePosition.PerCall);

            var apiKey = string.IsNullOrWhiteSpace(_options.ApiKey) ? "unused" : _options.ApiKey;
            var openAiClient = new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions);
            return openAiClient.GetChatClient(model).AsIChatClient();
        }
    }
}
