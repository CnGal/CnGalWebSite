using System.Collections.Frozen;
using Microsoft.Extensions.Caching.Memory;

namespace CnGalWebSite.APIServer.Application.AiContent;

public sealed class AiContentCache(IMemoryCache memoryCache)
{
    private static readonly TimeSpan Duration = TimeSpan.FromMinutes(2);
    private readonly SemaphoreSlim _refresh = new(1);
    private long _generation;

    internal void Invalidate() => Interlocked.Increment(ref _generation);

    internal async Task<Snapshot> GetAsync(Func<CancellationToken, Task<Snapshot>> load, CancellationToken cancellationToken)
    {
        if (TryRead(out var snapshot)) return snapshot;

        await _refresh.WaitAsync(cancellationToken);
        try
        {
            if (TryRead(out snapshot)) return snapshot;

            var generation = Volatile.Read(ref _generation);
            snapshot = await load(cancellationToken);
            if (generation == Volatile.Read(ref _generation))
                memoryCache.Set(this, (generation, snapshot), Duration);
            return snapshot;
        }
        finally
        {
            _refresh.Release();
        }
    }

    private bool TryRead(out Snapshot snapshot)
    {
        if (memoryCache.TryGetValue(this, out (long Generation, Snapshot Value) cached)
            && cached.Generation == Volatile.Read(ref _generation))
        {
            snapshot = cached.Value;
            return true;
        }

        snapshot = null;
        return false;
    }

    internal sealed record Snapshot(FrozenSet<int> TagIds, FrozenSet<int> GameIds);
}
