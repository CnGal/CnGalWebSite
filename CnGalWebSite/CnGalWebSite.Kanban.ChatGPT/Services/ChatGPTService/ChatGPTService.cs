using CnGalWebSite.Extensions;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Models.DeepSeek;
using CnGalWebSite.Kanban.ChatGPT.Models.GPT;
using CnGalWebSite.Kanban.ChatGPT.Services.SelfAnalysisService;
using CnGalWebSite.Kanban.ChatGPT.Services.UserAnalysisService;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService
{
    public sealed class ChatGPTService : IChatGPTService, IDisposable
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IKanbanChatClientFactory _chatClientFactory;
        private readonly ChatGptOptions _chatGptOptions;
        private readonly ILogger<ChatGPTService> _logger;
        private readonly IMemoryCache _memoryCache;
        private readonly IFunctionCallingService _functionCallingService;
        private readonly ISelfAnalysisService _selfAnalysisService;
        private readonly IUserAnalysisService _userAnalysisService;

        private readonly SlidingWindowRateLimiter _minuteLimiter;
        private readonly SlidingWindowRateLimiter _dayLimiter;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public ChatGPTService(
            IHttpClientFactory httpClientFactory,
            IKanbanChatClientFactory chatClientFactory,
            IOptions<ChatGptOptions> chatGptOptions,
            ILogger<ChatGPTService> logger,
            IMemoryCache memoryCache,
            IFunctionCallingService functionCallingService,
            ISelfAnalysisService selfAnalysisService,
            IUserAnalysisService userAnalysisService)
        {
            _httpClientFactory = httpClientFactory;
            _chatClientFactory = chatClientFactory;
            _chatGptOptions = chatGptOptions.Value;
            _logger = logger;
            _memoryCache = memoryCache;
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

        private async Task<decimal?> CheckBalanceAsync()
        {
            if (!Uri.TryCreate(_chatGptOptions.BaseAddress, UriKind.Absolute, out var baseUri)
                || baseUri is not { Scheme: "https", Host: "api.deepseek.com", IsDefaultPort: true })
            {
                return null;
            }

            try
            {
                var client = _httpClientFactory.CreateClient(KanbanHttpClients.Llm);
                using var balanceCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "/user/balance"));
                if (!string.IsNullOrWhiteSpace(_chatGptOptions.ApiKey))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _chatGptOptions.ApiKey);
                }

                using var httpResponse = await client.SendAsync(request, balanceCts.Token);
                if (!httpResponse.IsSuccessStatusCode)
                {
                    _logger.LogWarning("获取 DeepSeek 余额失败：HTTP {StatusCode}", (int)httpResponse.StatusCode);
                    return null;
                }

                var response = await httpResponse.Content.ReadFromJsonAsync<DeepSeekBalanceResponse>(_jsonOptions);
                var cnyBalance = response?.Balance_infos?.FirstOrDefault(b => b?.Currency == "CNY");
                if (decimal.TryParse(cnyBalance?.Total_balance, NumberStyles.Float, CultureInfo.InvariantCulture, out var totalBalance))
                {
                    _logger.LogInformation("获取 DeepSeek 余额：{Balance}", totalBalance);
                    return totalBalance;
                }

                _logger.LogWarning("获取 DeepSeek 余额失败：人民币余额缺失或无效");
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "检查余额失败，跳过余额检查");
                return null;
            }
        }

        public string? TryGetCache(List<ChatCompletionMessage> messages)
        {
            var json = JsonSerializer.Serialize(messages);
            var sha1 = json.GetSha1();

            if (_memoryCache.TryGetValue(sha1, out var value) && value is string reply)
            {
                _logger.LogInformation("GPT回复命中缓存，sha1：{CacheKey}，回复：{Reply}", sha1, reply);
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
            _memoryCache.Set(sha1, reply, options);
        }

        public void OnPostEviction(object key, object? obj, EvictionReason reason, object? state)
        {
            if (obj is string reply)
            {
                _logger.LogInformation("GPT回复缓存过期，sha1：{CacheKey}，回复：{Reply}", key, reply);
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

        public async Task<ChatGPTSendMessageResult> SendMessages(List<ChatCompletionMessage> messages)
        {
            if (messages == null || messages.Count == 0 || string.IsNullOrWhiteSpace(messages[^1].Content))
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "输入消息列表或最新内容为空"
                };
            }

            // 缓存键基于调用方输入的不可变快照，不在工具调用期间篡改调用方列表
            var snapshot = messages.Select(m => new ChatCompletionMessage
            {
                Role = m.Role,
                Content = m.Content,
            }).ToList();

            var cached = TryGetCache(snapshot);
            if (cached != null)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = cached
                };
            }

            // 每次用户对话仅执行 1 次限流与 1 次余额检查，避免多跳工具调用重复消耗配额
            if (!CheckLimit())
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "限流"
                };
            }

            var balance = await CheckBalanceAsync();
            if (balance is <= 1)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = "看板娘已进入冬眠模式"
                };
            }

            var lastContent = snapshot[^1].Content!;
            var preview = lastContent.Length >= 30
                ? $"{lastContent[..30].Replace("\n", "\n      ")}......"
                : lastContent;
            _logger.LogInformation("向ChatGPT发送消息：{Question}", preview);

            var chatMessages = snapshot.Select(ToAiMessage).ToList();
            var tools = _chatGptOptions.EnableFunctionCalling
                ? _functionCallingService.GetAiTools().ToList()
                : null;
            var chatOptions = DeepSeekCompatibilityPolicy.CreateChatOptions(_chatGptOptions.Model, 1.3f, tools);

            var maxDepth = Math.Max(1, _chatGptOptions.MaxRecursionDepth);
            DeepSeekUsageTracker.LastCacheHitTokens = null;

            using var rawClient = _chatClientFactory.CreateChatClient();
            using var guardedClient = new ToolLoopGuardChatClient(rawClient, maxDepth, _logger);

            IChatClient pipelineClient = tools is { Count: > 0 }
                ? new ChatClientBuilder(guardedClient)
                    .UseFunctionInvocation(configure: fi =>
                    {
                        fi.MaximumIterationsPerRequest = maxDepth;
                        fi.AllowConcurrentInvocation = false;
                        fi.IncludeDetailedErrors = false;
                        fi.FunctionInvoker = async (context, ct) =>
                        {
                            try
                            {
                                return await context.Function.InvokeAsync(context.Arguments, ct).ConfigureAwait(false);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "执行函数 {FunctionName} 失败", context.Function.Name);
                                throw new ToolExecutionFailedException(context.Function.Name, ex);
                            }
                        };
                    })
                    .Build()
                : guardedClient;

            ChatResponse response;
            try
            {
                response = await pipelineClient.GetResponseAsync(chatMessages, chatOptions);
            }
            catch (DuplicateToolCallException)
            {
                _logger.LogWarning("检测到重复的工具调用，终止递归");
                return new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = "看板娘陷入了重复的操作中..."
                };
            }
            catch (MaxToolIterationException)
            {
                _logger.LogWarning("检测到可能的无限递归，已达到最大递归深度 {Depth}", maxDepth);
                return new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = "看板娘陷入了思考的循环中..."
                };
            }
            catch (ToolExecutionFailedException)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "呜呜呜~~~"
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "请求 ChatGPT 回复失败");
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "请求 GPT API 失败"
                };
            }

            var reply = response.Text;
            LogUsage(reply, response.Usage, DeepSeekUsageTracker.LastCacheHitTokens);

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
                var snapshotForAnalysis = snapshot.ToList();
                snapshotForAnalysis.Add(new ChatCompletionMessage { Role = "assistant", Content = reply });
                _ = Task.Run(async () => await _selfAnalysisService.AnalyzeAndFuseSelfInfoAsync(reply));
                _ = Task.Run(async () => await _userAnalysisService.AnalyzeAndFuseUserInfoAsync(snapshotForAnalysis));
            }

            SetCache(snapshot, reply);

            return new ChatGPTSendMessageResult
            {
                Success = true,
                Message = reply
            };
        }

        internal static string FormatUsageSummary(UsageDetails? usage, long? deepSeekCacheHitTokens)
        {
            if (usage == null)
            {
                return string.Empty;
            }

            var totalTokens = usage.TotalTokenCount ?? 0;
            var outputTokens = usage.OutputTokenCount ?? 0;
            var inputTokens = usage.InputTokenCount ?? 0;
            var cacheHitTokens = usage.CachedInputTokenCount ?? deepSeekCacheHitTokens ?? 0;

            var outputPercent = totalTokens > 0
                ? (outputTokens * 100.0 / totalTokens).ToString("0.0", CultureInfo.InvariantCulture)
                : "0.0";
            var cachePercent = inputTokens > 0
                ? (cacheHitTokens * 100.0 / inputTokens).ToString("0.0", CultureInfo.InvariantCulture)
                : "0.0";

            return $"消耗 {totalTokens} Token，回复占比 {outputPercent}%（{outputTokens}），命中缓存 {cachePercent}%（{cacheHitTokens}）";
        }

        private void LogUsage(string? reply, UsageDetails? usage, long? deepSeekCacheHitTokens)
        {
            if (usage != null)
            {
                _logger.LogInformation("收到ChatGPT的回复：{Reply}\n      {UsageSummary}", reply, FormatUsageSummary(usage, deepSeekCacheHitTokens));
            }
            else
            {
                _logger.LogInformation("收到ChatGPT的回复：{Reply}", reply);
            }
        }

        private static ChatMessage ToAiMessage(ChatCompletionMessage msg)
        {
            var role = msg.Role?.ToLowerInvariant() switch
            {
                "system" => ChatRole.System,
                "assistant" => ChatRole.Assistant,
                "tool" => ChatRole.Tool,
                _ => ChatRole.User,
            };
            return new ChatMessage(role, msg.Content ?? string.Empty);
        }

        public void Dispose()
        {
            _minuteLimiter.Dispose();
            _dayLimiter.Dispose();
        }

        private sealed class DuplicateToolCallException : Exception { }
        private sealed class MaxToolIterationException : Exception { }
        private sealed class ToolExecutionFailedException(string functionName, Exception inner)
            : Exception($"Tool '{functionName}' failed", inner) { }

        /// <summary>
        /// 位于 FunctionInvokingChatClient 下层的薄守卫：检测完全相同的连续工具调用与最大轮次上限。
        /// </summary>
        private sealed class ToolLoopGuardChatClient(IChatClient innerClient, int maxIterations, ILogger logger)
            : DelegatingChatClient(innerClient)
        {
            private int _turnCount;
            private string? _lastToolCallHash;

            public override async Task<ChatResponse> GetResponseAsync(
                IEnumerable<ChatMessage> messages,
                ChatOptions? options = null,
                CancellationToken cancellationToken = default)
            {
                var response = await base.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);

                var functionCalls = response.Messages
                    .SelectMany(m => m.Contents.OfType<FunctionCallContent>())
                    .ToList();

                if (functionCalls.Count > 0)
                {
                    _turnCount++;
                    var currentHash = ComputeToolCallHash(functionCalls);
                    if (string.Equals(currentHash, _lastToolCallHash, StringComparison.Ordinal))
                    {
                        throw new DuplicateToolCallException();
                    }

                    if (_turnCount >= maxIterations)
                    {
                        logger.LogWarning("工具调用轮次达到上限 {MaxIterations}", maxIterations);
                        throw new MaxToolIterationException();
                    }

                    _lastToolCallHash = currentHash;
                }
                else
                {
                    _turnCount = 0;
                    _lastToolCallHash = null;
                }

                return response;
            }

            private static string ComputeToolCallHash(List<FunctionCallContent> toolCalls)
            {
                var sb = new StringBuilder();
                foreach (var call in toolCalls)
                {
                    sb.Append(call.Name)
                      .Append(':')
                      .Append(JsonSerializer.Serialize(call.Arguments))
                      .Append(';');
                }

                return sb.ToString().GetSha1();
            }
        }
    }
}
