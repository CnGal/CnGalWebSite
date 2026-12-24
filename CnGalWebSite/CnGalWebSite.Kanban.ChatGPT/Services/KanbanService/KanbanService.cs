using CnGalWebSite.EventBus.Models;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Extensions;
using CnGalWebSite.Kanban.ChatGPT.Models.GPT;
using CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService;
using CnGalWebSite.Kanban.ChatGPT.Services.UserProfileService;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.KanbanService
{
    public class KanbanService(
        IMemoryCache memoryCache,
        ILogger<KanbanService> logger,
        IOptions<ChatGptOptions> chatGptOptions,
        IChatGPTService chatGPTService,
        IUserProfileService userProfileService) : IKanbanService
    {
        private readonly IMemoryCache _memoryCache = memoryCache;
        private readonly IChatGPTService _chatGPTService = chatGPTService;
        private readonly ILogger<KanbanService> _logger = logger;
        private readonly ChatGptOptions _chatGptOptions = chatGptOptions.Value;
        private readonly IUserProfileService _userProfileService = userProfileService;

        public void SetCache(List<ChatCompletionMessage> messages, string userId)
        {
            MemoryCacheEntryOptions options = new()
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1)
            };

            _ = options.RegisterPostEvictionCallback(OnPostEviction);

            // 存储独立快照，防止并发请求共享并修改同一 List 实例
            var snapshot = CloneMessages(messages);
            _memoryCache.Set(userId, snapshot, options);
        }

        public void OnPostEviction(object key, object? obj, EvictionReason reason, object? state)
        {
            if (obj is List<ChatCompletionMessage> messageList)
            {
                _logger.LogInformation("用户对话记录缓存过期，用户Id：{UserId}，对话次数：{Turns}", key, messageList.Count(s => s.Role == "user"));
            }
        }

        public async Task<ChatGPTSendMessageResult> GetReply(string message, string userId, bool first, int messageMax)
        {
            var datetime = DateTime.Now.ToCstTime();

            if (string.IsNullOrWhiteSpace(userId))
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "用户Id为空"
                };
            }

            if (string.IsNullOrWhiteSpace(message) && first == false)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "消息为空"
                };
            }

            if (message != null && message.Length > _chatGptOptions.MaxMessageLength)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "消息长度超过上限"
                };
            }

            List<ChatCompletionMessage> workingList;
            if (_memoryCache.TryGetValue(userId, out var value) && value is List<ChatCompletionMessage> cachedList)
            {
                workingList = CloneMessages(cachedList);
                _logger.LogInformation("用户对话记录命中缓存，用户Id：{UserId}，对话次数：{Turns}", userId, workingList.Count(s => s.Role == "user"));
            }
            else
            {
                first = true;
                workingList = new List<ChatCompletionMessage>();
            }

            if (workingList.Count(s => s.Role == "user") >= messageMax && first == false)
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "对话次数达到上限"
                };
            }

            var cache = false;
            if (first)
            {
                if (workingList.Count > 1)
                {
                    workingList.RemoveRange(2, workingList.Count - 2);
                    cache = true;
                    _logger.LogInformation("用户清空对话记录，但是返回缓存：{CachedReply}", workingList[1].Content);
                }
                else
                {
                    workingList.Clear();

                    var sys = _chatGptOptions.SystemMessageTemplate;
                    if (string.IsNullOrWhiteSpace(sys))
                    {
                        return new ChatGPTSendMessageResult
                        {
                            Success = false,
                            Message = "消息模板为空"
                        };
                    }

                    sys = sys.Replace("{time}", datetime.ToString("HH:mm:ss"));
                    sys = sys.Replace("{date}", datetime.ToString("yyyy年MM月dd日"));

                    workingList.Add(new ChatCompletionMessage
                    {
                        Role = "system",
                        Content = sys
                    });
                }
            }
            else
            {
                workingList.Add(new ChatCompletionMessage
                {
                    Role = "user",
                    Content = message
                });
            }

            ChatGPTSendMessageResult result;
            if (!cache)
            {
                result = await _chatGPTService.SendMessages(workingList);
                if (!result.Success)
                {
                    return new ChatGPTSendMessageResult
                    {
                        Success = false,
                        Message = result.Message
                    };
                }

                workingList.Add(new ChatCompletionMessage
                {
                    Role = "assistant",
                    Content = result.Message,
                });
            }
            else
            {
                result = new ChatGPTSendMessageResult
                {
                    Success = true,
                    Message = workingList[1].Content
                };
            }

            SetCache(workingList, userId);

            return result;
        }

        public async Task<ChatGPTSendMessageResult> GetGroupReply(List<KanbanGroupMessageModel> messages)
        {
            var messageList = new List<ChatCompletionMessage>();
            var datetime = DateTime.Now.ToCstTime();

            var sys = _chatGptOptions.SystemMessageTemplate;
            if (string.IsNullOrWhiteSpace(sys))
            {
                return new ChatGPTSendMessageResult
                {
                    Success = false,
                    Message = "消息模板为空"
                };
            }

            sys = sys.Replace("{time}", datetime.ToString("HH:mm:ss"));
            sys = sys.Replace("{date}", datetime.ToString("yyyy年MM月dd日"));

            if (!_chatGptOptions.DisablePersonalizedSystem)
            {
                var lastUserMessage = messages.LastOrDefault(m => !m.IsAssistant);
                var userIdForPersonalization = lastUserMessage?.Id.ToString() ?? "global";
                sys = await _userProfileService.GetPersonalizedSystemMessageAsync(userIdForPersonalization, sys);
            }

            messageList.Add(new ChatCompletionMessage
            {
                Role = "system",
                Content = sys
            });

            var user = _chatGptOptions.SampleUser;
            var kanban = _chatGptOptions.SampleKanban;
            if (!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(kanban))
            {
                messageList.Add(new ChatCompletionMessage
                {
                    Role = "user",
                    Content = user
                });
                messageList.Add(new ChatCompletionMessage
                {
                    Role = "assistant",
                    Content = kanban
                });
            }

            messageList.AddRange(messages.Select(s => new ChatCompletionMessage
            {
                Role = s.IsAssistant ? "assistant" : "user",
                Content = s.IsAssistant ? s.Text : $"[UserID:{s.Id}]【{s.Name}】\n{s.Text}"
            }));

            return await _chatGPTService.SendMessages(messageList);
        }

        private static List<ChatCompletionMessage> CloneMessages(List<ChatCompletionMessage> source) =>
            source.Select(m => new ChatCompletionMessage
            {
                Role = m.Role,
                Content = m.Content,
            }).ToList();
    }
}
