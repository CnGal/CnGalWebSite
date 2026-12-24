using Microsoft.JSInterop;

namespace CnGalWebSite.UnitTest;

internal sealed class RecordingJsRuntime : IJSRuntime, IJSObjectReference, IDisposable
{
    public List<string> Calls { get; } = [];
    public Action<string>? BeforeInvoke { get; set; }

    public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
    {
        Calls.Add(identifier);
        BeforeInvoke?.Invoke(identifier);
        return ValueTask.FromResult(typeof(T) == typeof(IJSObjectReference) ? (T)(object)this : default!);
    }

    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args)
    {
        token.ThrowIfCancellationRequested();
        Calls.Add(identifier);
        BeforeInvoke?.Invoke(identifier);
        return ValueTask.FromResult(typeof(T) == typeof(IJSObjectReference) ? (T)(object)this : default!);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    public void Dispose() { }
}
