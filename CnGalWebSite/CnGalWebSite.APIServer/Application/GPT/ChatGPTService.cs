using CnGalWebSite.APIServer.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI;
using System;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Application.GPT
{
    public class ChatGPTService : IChatGPTService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IOptions<ChatGptOptions> _chatGptOptions;
        private readonly ILogger<ChatGPTService> _logger;

        private static readonly Lock LimiterLock = new();
        private static int _configuredPermitLimit;
        private static SlidingWindowRateLimiter _rateLimiter;

        public ChatGPTService(
            IHttpClientFactory httpClientFactory,
            IOptions<ChatGptOptions> chatGptOptions,
            ILogger<ChatGPTService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _chatGptOptions = chatGptOptions;
            _logger = logger;
        }

        private static bool TryAcquireRateLimit(int permitLimit)
        {
            if (permitLimit <= 0)
            {
                return false;
            }

            SlidingWindowRateLimiter limiter;
            lock (LimiterLock)
            {
                if (_rateLimiter == null || _configuredPermitLimit != permitLimit)
                {
                    _rateLimiter?.Dispose();
                    _configuredPermitLimit = permitLimit;
                    _rateLimiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 6,
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                }

                limiter = _rateLimiter;
            }

            using var lease = limiter.AttemptAcquire(1);
            return lease.IsAcquired;
        }

        public async Task<string> GetReply(string question)
        {
            var chatGpt = _chatGptOptions.GetOptional(ChatGptOptions.SectionName);
            var datetime = DateTime.Now.ToCstTime();

            // 线程安全滑动窗口限流
            if (!TryAcquireRateLimit(chatGpt.GlobalRequestsPerMinute))
            {
                return "哀家累了呢~";
            }

            var sys = chatGpt.SystemMessageTemplate;
            var user = chatGpt.UserMessageTemplate;

            question = (question ?? string.Empty).Replace("看板娘", "").Replace("[@3257277748]", "");
            sys = sys.Replace("{date}", datetime.ToString("yyyy年MM月dd日"));
            user = user.Replace("{question}", question);

            _logger.LogInformation("向ChatGPT发送消息：{Question}", question);

            try
            {
                var httpClient = _httpClientFactory.CreateClient(ApiHttpClients.Llm);
                var clientOptions = new OpenAIClientOptions
                {
                    Endpoint = BuildV1Endpoint(chatGpt.BaseAddress),
                    Transport = new HttpClientPipelineTransport(httpClient),
                    RetryPolicy = new ClientRetryPolicy(0),
                    NetworkTimeout = Timeout.InfiniteTimeSpan,
                };
                clientOptions.AddPolicy(new BifrostThinkingPolicy(), PipelinePosition.PerCall);

                var model = string.IsNullOrWhiteSpace(chatGpt.Model) ? "gpt-3.5-turbo" : chatGpt.Model;
                var apiKey = string.IsNullOrWhiteSpace(chatGpt.ApiKey) ? "unused" : chatGpt.ApiKey;
                using var chatClient = new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions)
                    .GetChatClient(model)
                    .AsIChatClient();

                var messages = new List<ChatMessage>
                {
                    new(ChatRole.System, sys),
                    new(ChatRole.User, user),
                };

                var response = await chatClient.GetResponseAsync(messages);
                var reply = response.Text;
                if (string.IsNullOrWhiteSpace(reply))
                {
                    return null;
                }

                _logger.LogInformation("收到ChatGPT的回复：{Reply}", reply);
                return reply;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "请求 ChatGPT 回复失败");
                return null;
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

        /// <summary>
        /// 兼容 Bifrost 网关：附加透传请求头并在标准小写 OpenAI 请求体中注入 thinking=disabled。
        /// </summary>
        private sealed class BifrostThinkingPolicy : PipelinePolicy
        {
            public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
            {
                ApplyBifrostHeadersAndPayload(message.Request);
                ProcessNext(message, pipeline, currentIndex);
            }

            public override ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
            {
                ApplyBifrostHeadersAndPayload(message.Request);
                return ProcessNextAsync(message, pipeline, currentIndex);
            }

            private static void ApplyBifrostHeadersAndPayload(PipelineRequest request)
            {
                request.Headers.Set("x-bf-passthrough-extra-params", "true");

                if (request.Content == null)
                {
                    return;
                }

                using var ms = new MemoryStream();
                request.Content.WriteTo(ms);
                var root = JsonNode.Parse(ms.ToArray()) as JsonObject;
                if (root == null)
                {
                    return;
                }

                root["thinking"] = new JsonObject { ["type"] = "disabled" };
                request.Content = BinaryContent.Create(BinaryData.FromBytes(Encoding.UTF8.GetBytes(root.ToJsonString())));
            }
        }
    }
}
