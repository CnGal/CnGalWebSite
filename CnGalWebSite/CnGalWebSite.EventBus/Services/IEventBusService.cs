using CnGalWebSite.EventBus.Models;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.EventBus.Services
{
    public interface IEventBusService
    {
        Task SendQQMessageAsync(QQMessageModel model, CancellationToken cancellationToken = default);

        Task RecieveQQMessageAsync(Func<QQMessageModel, Task> handler, CancellationToken cancellationToken = default);

        Task SendQQGroupMessageAsync(QQGroupMessageModel model, CancellationToken cancellationToken = default);

        Task RecieveQQGroupMessageAsync(Func<QQGroupMessageModel, Task> handler, CancellationToken cancellationToken = default);

        Task SendRunTimedTaskAsync(RunTimedTaskModel model, CancellationToken cancellationToken = default);

        Task ConsumeTimedTasksAsync(Func<RunTimedTaskModel, Task> handler, Action<bool> setConnected, CancellationToken cancellationToken);

        Task CreateKanbanServerAsync(Func<KanbanChatGPTSendModel, Task<KanbanChatGPTReceiveModel>> handler, CancellationToken cancellationToken = default);

        Task CreateKanbanGroupServerAsync(Func<KanbanGroupGptModel, Task<KanbanChatGPTReceiveModel>> handler, CancellationToken cancellationToken = default);

        Task CreateSensitiveWordsCheckServerAsync(Func<SensitiveWordsCheckModel, Task<SensitiveWordsResultModel>> handler, CancellationToken cancellationToken = default);

        Task InitRpcClientAsync(CancellationToken cancellationToken = default);

        Task<KanbanChatGPTReceiveModel> CallKanbanChatGPT(KanbanChatGPTSendModel model, CancellationToken cancellationToken = default);

        Task<KanbanChatGPTReceiveModel> CallKanbanGroupChatGPT(KanbanGroupGptModel model, CancellationToken cancellationToken = default);

        Task<SensitiveWordsResultModel> CallSensitiveWordsCheck(SensitiveWordsCheckModel model, CancellationToken cancellationToken = default);
    }
}
