using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.EventBus.Services
{
    public interface IEventBus : IAsyncDisposable
    {
        Task SendMessageAsync<T>(string queue, T message, CancellationToken cancellationToken = default);

        Task SubscribeMessagesAsync<T>(string queue, Func<T, Task> handler, CancellationToken cancellationToken = default);

        Task CreateRpcServerAsync<TInput, TOutput>(string queue, Func<TInput, Task<TOutput>> handler, CancellationToken cancellationToken = default);

        Task InitRpcClientAsync(CancellationToken cancellationToken = default);

        Task<TOutput> CallRpcAsync<TInput, TOutput>(string queue, TInput input, CancellationToken cancellationToken = default);
    }
}
