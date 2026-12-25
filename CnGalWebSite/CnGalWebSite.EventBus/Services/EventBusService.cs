using CnGalWebSite.EventBus.Models;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.EventBus.Services
{
    public class EventBusService(IEventBus eventBus) : IEventBusService
    {
        private readonly IEventBus _eventBus = eventBus;

        public Task SendQQMessageAsync(QQMessageModel model, CancellationToken cancellationToken = default)
        {
            return _eventBus.SendMessageAsync("qq", model, cancellationToken);
        }

        public Task RecieveQQMessageAsync(Func<QQMessageModel, Task> handler, CancellationToken cancellationToken = default)
        {
            return _eventBus.SubscribeMessagesAsync("qq", handler, cancellationToken);
        }

        public Task SendQQGroupMessageAsync(QQGroupMessageModel model, CancellationToken cancellationToken = default)
        {
            return _eventBus.SendMessageAsync("qq_group", model, cancellationToken);
        }

        public Task RecieveQQGroupMessageAsync(Func<QQGroupMessageModel, Task> handler, CancellationToken cancellationToken = default)
        {
            return _eventBus.SubscribeMessagesAsync("qq_group", handler, cancellationToken);
        }

        public Task SendRunTimedTaskAsync(RunTimedTaskModel model, CancellationToken cancellationToken = default)
        {
            return _eventBus.SendMessageAsync("timed_task", model, cancellationToken);
        }

        public Task ConsumeTimedTasksAsync(Func<RunTimedTaskModel, Task> handler, Action<bool> setConnected, CancellationToken cancellationToken)
        {
            return _eventBus.ConsumeMessagesAsync("timed_task", handler, setConnected, cancellationToken);
        }

        public Task CreateKanbanServerAsync(Func<KanbanChatGPTSendModel, Task<KanbanChatGPTReceiveModel>> handler, CancellationToken cancellationToken = default)
        {
            return _eventBus.CreateRpcServerAsync("kanban_chatgpt", handler, cancellationToken);
        }

        public Task CreateKanbanGroupServerAsync(Func<KanbanGroupGptModel, Task<KanbanChatGPTReceiveModel>> handler, CancellationToken cancellationToken = default)
        {
            return _eventBus.CreateRpcServerAsync("kanban_group_chatgpt", handler, cancellationToken);
        }

        public Task CreateSensitiveWordsCheckServerAsync(Func<SensitiveWordsCheckModel, Task<SensitiveWordsResultModel>> handler, CancellationToken cancellationToken = default)
        {
            return _eventBus.CreateRpcServerAsync("sensitive_words_check", handler, cancellationToken);
        }

        /// <summary>
        /// 幂等初始化 RPC 客户端回调队列（CallRpcAsync 亦会在需要时自动初始化）。
        /// </summary>
        public Task InitRpcClientAsync(CancellationToken cancellationToken = default)
        {
            return _eventBus.InitRpcClientAsync(cancellationToken);
        }

        public Task<KanbanChatGPTReceiveModel> CallKanbanGroupChatGPT(KanbanGroupGptModel model, CancellationToken cancellationToken = default)
        {
            return _eventBus.CallRpcAsync<KanbanGroupGptModel, KanbanChatGPTReceiveModel>("kanban_group_chatgpt", model, cancellationToken);
        }

        public Task<KanbanChatGPTReceiveModel> CallKanbanChatGPT(KanbanChatGPTSendModel model, CancellationToken cancellationToken = default)
        {
            return _eventBus.CallRpcAsync<KanbanChatGPTSendModel, KanbanChatGPTReceiveModel>("kanban_chatgpt", model, cancellationToken);
        }

        public Task<SensitiveWordsResultModel> CallSensitiveWordsCheck(SensitiveWordsCheckModel model, CancellationToken cancellationToken = default)
        {
            return _eventBus.CallRpcAsync<SensitiveWordsCheckModel, SensitiveWordsResultModel>("sensitive_words_check", model, cancellationToken);
        }
    }
}
