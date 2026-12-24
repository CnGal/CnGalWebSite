using CnGalWebSite.Core.Services;
using CnGalWebSite.Extensions;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Models.GPT;
using CnGalWebSite.Kanban.ChatGPT.Services.SensitiveWords;
using CnGalWebSite.Kanban.ChatGPT.Services.UserProfileService;
using CnGalWebSite.Kanban.ChatGPT.Services.UserAnalysisService;
using CnGalWebSite.Kanban.ChatGPT.Services.SelfAnalysisService;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using CnGalWebSite.Kanban.ChatGPT.Models.DeepSeek;

namespace CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService
{
    public class ChatGPTService : IChatGPTService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ChatGptOptions _chatGptOptions;
        private readonly ILogger<ChatGPTService> _logger;
        private readonly IMemoryCache _memoryCache;
        private readonly ISensitiveWordService _sensitiveWordService;
        private readonly IFunctionCallingService _functionCallingService;
        private readonly ISelfAnalysisService _selfAnalysisService;
        private readonly IUserAnalysisService _userAnalysisService;

        private readonly SlidingWindowRateLimiter _minuteLimiter;
        private readonly SlidingWindowRateLimiter _dayLimiter;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public ChatGPTService(IHttpClientFactory httpClientFactory, IOptions<ChatGptOptions> chatGptOptions, ILogger<ChatGPTService> logger,
            IMemoryCache memoryCache, ISensitiveWordService sensitiveWordService, IFunctionCallingService functionCallingService, ISelfAnalysisService selfAnalysisService, IUserAnalysisService userAnalysisService)
        {
            _httpClientFactory = httpClientFactory;
            _chatGptOptions = chatGptOptions.Value;
            _logger = logger;
            _memoryCache = memoryCache;
            _sensitiveWordService = sensitiveWordService;
            _functionCallingService = functionCallingService;
            _selfAnalysisService = selfAnalysisService;
            _userAnalysisService = userAnalysisService;

            _minuteLimiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, _chatGptOptions.GlobalRequestsPerMinute),
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0,
                AutoReplenishment = true
            });
            _dayLimiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, _chatGptOptions.GlobalRequestsPerDay),
                Window = TimeSpan.FromDays(1),
                SegmentsPerWindow = 24,
                QueueLimit = 0,
                AutoReplenishment = true
            });
        }

        private async Task<double> CheckBalance()
        {
            var client = _httpClientFactory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.deepseek.com/user/balance");
            if (!string.IsNullOrWhiteSpace(_chatGptOptions.ApiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _chatGptOptions.ApiKey);
            }

            using var httpResponse = await client.SendAsync(request);
            if (!httpResponse.IsSuccessStatusCode)
            {
                _logger.LogError("获取 DeepSeek 余额失败：HTTP {statusCode}", (int)httpResponse.StatusCode);
                return 0.0;
            }

            var response = await httpResponse.Content.ReadFromJsonAsync<DeepSeekBalanceResponse>(_jsonOptions);

            if (response == null)
            {
                _logger.LogError("获取 DeepSeek 余额失败：API 返回空");
                return 0.0;
            }

            var cnyBalance = response.Balance_infos?.FirstOrDefault(b => b.Currency == "CNY");
            if (cnyBalance != null && double.TryParse(cnyBalance.Total_balance, out var totalBalance))
            {
                _logger.LogInformation("获取 DeepSeek 余额：{}", totalBalance);
                return totalBalance;
            }

            _logger.LogError("获取 DeepSeek 余额失败：找不到人民币账单");

            return 0.0;
        }

        public string? TryGetCache(List<ChatCompletionMessage> messages)
        {
            var json = JsonSerializer.Serialize(messages);
            var sha1 = json.GetSha1();

            // 尝试从缓存中获取GPT回复
            if (_memoryCache.TryGetValue(sha1, out var value) && value is string reply)
            {
                _logger.LogInformation("GPT回复命中缓存，sha1：{userId}，回复：{reply}\n", sha1, reply);
                return reply;
            }

            return null;
        }


        public void SetCache(List<ChatCompletionMessage> messages, string reply)
        {
            var json = JsonSerializer.Serialize(messages);
            var sha1 = json.GetSha1();

            MemoryCacheEntryOptions options = new()
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1)
            };

            _ = options.RegisterPostEvictionCallback(OnPostEviction);

            // 缓存GPT回复
            _memoryCache.Set(sha1, reply, options);
        }

        public void OnPostEviction(object key, object? obj, EvictionReason reason, object? state)
        {
            if (obj is string reply)
            {
                _logger.LogInformation("GPT回复缓存过期，sha1：{userId}，回复：{reply}\n", key, reply);
            }
        }

        public bool CheckLimit()
        {
            using var minuteLease = _minuteLimiter.AttemptAcquire(1);
            if (!minuteLease.IsAcquired)
            {
                return false;
            }

            using var dayLease = _dayLimiter.AttemptAcquire(1);
            return dayLease.IsAcquired;
        }

        private string GetToolCallHash(List<ToolCall> toolCalls)
        {
            if (toolCalls == null || !toolCalls.Any())
                return string.Empty;

            var sb = new StringBuilder();
            foreach (var call in toolCalls)
            {
                sb.Append(call.Function.Name)
                  .Append(':')
                  .Append(call.Function.Arguments)
                  .Append(';');
            }
            return sb.ToString().GetSha1();
        }

        public Task<ChatGPTSendMessageResult> SendMessages(List<ChatCompletionMessage> messages)
            => SendMessages(messages, 0, null);

        private async Task<ChatGPTSendMessageResult> SendMessages(List<ChatCompletionMessage> messages, int _recursionCount, string? _lastToolCallHash)
        {
            // 检查递归深度
            if (_recursionCount >= _chatGptOptions.MaxRecursionDepth)
            {
                _logger.LogWarning("检测到可能的无限递归，已达到最大递归深度 {depth}", _chatGptOptions.MaxRecursionDepth);

                _recursionCount = 0;

                return new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = "看板娘陷入了思考的循环中..."
                };
            }

            _recursionCount++;

            // 判断空值
            if (messages.Count == 0 || string.IsNullOrWhiteSpace(messages.Last().Content))
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "输入消息列表或最新内容为空"
                };
            }

            // 检查缓存
            var cache = TryGetCache(messages);
            if (cache != null)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = cache
                };
            }

            //检查上限
            if (CheckLimit() == false)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "限流"
                };
            }

            string? reply = null;

            // 检查余额（仅 DeepSeek 官方 API 时）
            var apiUrl = _chatGptOptions.BaseAddress;
            if (apiUrl.Contains("api.deepseek.com"))
            {
                try
                {
                    var balance = await CheckBalance();
                    if (balance <= 1)
                    {
                        return new ChatGPTSendMessageResult
                        {
                            Success = true,
                            Message = "看板娘已进入冬眠模式"
                        };
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "检查余额失败，跳过余额检查");
                }
            }

            // 检查敏感词 如果属于递归调用，不对内部输入检查敏感词
            var words = new List<string>();
            if (_recursionCount <= 1)
            {
                //words = await _sensitiveWordService.Check(messages.Last().Content!);
            }

            if (words.Count != 0)
            {
                _logger.LogError("提问中检查到 {re} 个敏感词：\n      {}", words.Count, string.Join("\n      ", words));

                // 默认回复
                reply = "看板娘不知道哦~";
            }
            else
            {
                //日志
                _logger.LogInformation("向ChatGPT发送消息：{question}\n", messages.Last().Content!.Length >= 30 ? ($"{messages.Last().Content![..30].Replace("\n", "\n      ")}......") : messages.Last().Content!);

                // api
                var url = _chatGptOptions.BaseAddress;

                var model = new ChatCompletionModel
                {
                    Model = _chatGptOptions.Model,
                    Messages = messages,
                    reasoning_effort = "none"
                };


                if (_chatGptOptions.EnableFunctionCalling)
                {
                    // 添加可用的工具
                    var tools = _functionCallingService.GetAvailableTools();
                    if (tools.Any())
                    {
                        model.Tools = tools;
                    }
                }

                var httpClient = _httpClientFactory.CreateClient();
                using var request = model.CreateRequest(url!);
                if (!string.IsNullOrWhiteSpace(_chatGptOptions.ApiKey))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _chatGptOptions.ApiKey);
                }

                using var response = await httpClient.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("请求ChatGPT回复失败，正文：{msg}", await response.Content.ReadAsStringAsync());
                    return new ChatGPTSendMessageResult
                    {
                        Success = false,
                        Message = "请求 GPT API 失败"
                    };
                }

                string jsonContent = await response.Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<ChatResult>(jsonContent, _jsonOptions);

                if (result == null)
                {
                    return new ChatGPTSendMessageResult
                    {
                        Success = false,
                        Message = "回复为空"
                    };
                }

                var responseMessage = result.Choices?.FirstOrDefault()?.Message;
                reply = responseMessage?.Content;

                // 调用完直接输出用量统计
                if (result.Usage is { } usage)
                    _logger.LogInformation("收到ChatGPT的回复：{reply}\n      消耗 {} Token，回复占比 {}%（{}），命中缓存 {}%（{}）\n", reply, usage.Total_tokens, (usage.Completion_tokens * 100.0 / usage.Total_tokens).ToString("0.0"), usage.Completion_tokens, (usage.prompt_cache_hit_tokens * 100.0 / usage.Prompt_tokens).ToString("0.0"), usage.prompt_cache_hit_tokens);
                else
                    _logger.LogInformation("收到ChatGPT的回复：{reply}\n", reply);


                // 处理函数调用
                var toolCalls = responseMessage?.tool_calls;

                bool toolFail = false;

                if (toolCalls != null && toolCalls.Count != 0)
                {
                    // 检查是否与上一次工具调用相同
                    var currentHash = GetToolCallHash(toolCalls);
                    if (currentHash == _lastToolCallHash)
                    {
                        _logger.LogWarning("检测到重复的工具调用，终止递归");

                        _lastToolCallHash = null;

                        return new ChatGPTSendMessageResult
                        {
                            Success = true,
                            Message = "看板娘陷入了重复的操作中..."
                        };
                    }
                    _lastToolCallHash = currentHash;

                    var toolMessages = new List<ChatCompletionMessage>();

                    foreach (var toolCall in toolCalls)
                    {
                        try
                        {
                            var functionResult = await _functionCallingService.ExecuteFunction(
                                toolCall.Function.Name,
                                toolCall.Function.Arguments
                            );

                            toolMessages.Add(new ChatCompletionMessage
                            {
                                Role = "tool",
                                Content = functionResult,
                                tool_call_id = toolCall.Id
                            });
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "执行函数 {functionName} 失败", toolCall.Function.Name);
                            toolFail = true;
                            break;
                        }
                    }

                    if (toolFail == false)
                    {
                        messages.Add(responseMessage!);
                        messages.AddRange(toolMessages);

                        // 继续对话
                        return await SendMessages(messages, _recursionCount, _lastToolCallHash);
                    }
                }
                else
                {
                    // 重置递归计数和工具调用哈希
                    _recursionCount = 0;
                    _lastToolCallHash = null;
                }

                // 调用工具失败
                if (toolFail)
                {
                    return new ChatGPTSendMessageResult
                    {
                        Success = false,
                        Message = "呜呜呜~~~"
                    };
                }

                if (string.IsNullOrWhiteSpace(reply))
                {
                    return new ChatGPTSendMessageResult
                    {
                        Success = false,
                        Message = "回复为空"
                    };
                }
                if (!_chatGptOptions.DisablePersonalizedSystem)
                {
                    // 【优化后】使用智能融合分析，减少数据冗余
                    _ = Task.Run(async () => await _selfAnalysisService.AnalyzeAndFuseSelfInfoAsync(reply));

                    // 【重要改进】使用新的智能融合方法而非增量记录
                    _ = Task.Run(async () => await _userAnalysisService.AnalyzeAndFuseUserInfoAsync(messages));
                }


                // 检查敏感词
                //words = await _sensitiveWordService.Check(reply);
                //if (words.Count != 0)
                //{
                //    _logger.LogError("回复中检查到 {re} 个敏感词：\n      {}", words.Count, string.Join("\n      ", words));

                //    // 默认回复
                //    reply = "看板娘不知道哦~";
                //}
            }

            // 缓存回复
            if (!string.IsNullOrWhiteSpace(reply))
            {
                SetCache(messages, reply);
            }

            return new ChatGPTSendMessageResult
            {
                Success = true,
                Message = reply
            };
        }
    }
}
