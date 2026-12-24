using CnGalWebSite.Kanban.ChatGPT.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;
using System;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService
{
    public interface IKanbanChatClientFactory
    {
        IChatClient CreateChatClient(string? modelOverride = null);
    }

    /// <summary>在每次模型响应上补全用量，工具调用中间件负责汇总各轮统计。</summary>
    internal sealed class DeepSeekCompatibilityPolicy(IChatClient inner) : DelegatingChatClient(inner)
    {
        public override async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var response = await base.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            if (response.Usage is { CachedInputTokenCount: null } usage
                && response.RawRepresentation is OpenAI.Chat.ChatCompletion { Usage: { } rawUsage })
            {
                // SDK 保留供应商的扩展字段，只读取 usage，避免重复解析整份回复。
                using var json = JsonDocument.Parse(ModelReaderWriter.Write(rawUsage).ToMemory());
                if (json.RootElement.TryGetProperty("prompt_cache_hit_tokens", out var hits)
                    && hits.ValueKind == JsonValueKind.Number && hits.TryGetInt64(out var count) && count >= 0)
                {
                    usage.CachedInputTokenCount = count;
                }
            }

            return response;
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

            var apiKey = string.IsNullOrWhiteSpace(_options.ApiKey) ? "unused" : _options.ApiKey;
            var openAiClient = new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions);
            return new DeepSeekCompatibilityPolicy(openAiClient.GetChatClient(model).AsIChatClient());
        }
    }
}
