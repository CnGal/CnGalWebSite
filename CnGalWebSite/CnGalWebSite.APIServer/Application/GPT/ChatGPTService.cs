using CnGalWebSite.Core.Services;
using CnGalWebSite.RobotClient.DataModels.GPT;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Application.GPT
{
    public class ChatGPTService : IChatGPTService
    {
        private readonly IHttpService _httpService;
        private readonly IOptions<ChatGptOptions> _chatGptOptions;
        private readonly ILogger<ChatGPTService> _logger;

        private static readonly Lock LimiterLock = new();
        private static int _configuredPermitLimit;
        private static SlidingWindowRateLimiter _rateLimiter;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public ChatGPTService(IHttpService httpService, IOptions<ChatGptOptions> chatGptOptions, ILogger<ChatGPTService> logger)
        {
            _httpService = httpService;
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
            var httpClient = await _httpService.GetClientAsync();
            var chatGpt = _chatGptOptions.GetOptional(ChatGptOptions.SectionName);

            var datetime = DateTime.Now.ToCstTime();

            // 线程安全滑动窗口限流
            if (!TryAcquireRateLimit(chatGpt.GlobalRequestsPerMinute))
            {
                return "哀家累了呢~";
            }

            //读取配置
            var sys = chatGpt.SystemMessageTemplate;
            var user = chatGpt.UserMessageTemplate;
            var url = chatGpt.BaseAddress;

            //替换文字
            question = question.Replace("看板娘", "").Replace("[@3257277748]", "");

            //填充消息模板
            sys = sys.Replace("{date}", datetime.ToString("yyyy年MM月dd日"));
            user = user.Replace("{question}", question);

            //日志
            _logger.LogInformation("向ChatGPT发送消息：{question}", question);

            var model = new ChatCompletionModel
            {
                Messages = new List<ChatCompletionMessage>
                {
                    new ChatCompletionMessage
                    {
                        Role = "system",
                        Content = sys
                    },
                    new ChatCompletionMessage
                    {
                        Role = "user",
                        Content = user
                    }
                }
            };
            var json = JsonSerializer.Serialize(model);
            using var request = new HttpRequestMessage(HttpMethod.Post, url + "v1/chat/completions")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chatGpt.ApiKey);
            request.Headers.TryAddWithoutValidation("x-bf-passthrough-extra-params", "true");

            using var response = await httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var jsonContent = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<ChatResult>(jsonContent, _jsonOptions);

            var reply = result?.Choices?.FirstOrDefault()?.Message?.Content;
            if (string.IsNullOrWhiteSpace(reply))
            {
                return null;
            }

            _logger.LogInformation("收到ChatGPT的回复：{reply}", reply);

            return reply;
        }
    }
}
