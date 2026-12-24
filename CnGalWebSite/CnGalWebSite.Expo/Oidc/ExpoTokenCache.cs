#nullable enable
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.Extensions.Caching.Memory;
using System;

namespace CnGalWebSite.Expo.Oidc;

/// <summary>
/// 进程内有界令牌缓存（Singleton），在 OIDC 登录回调与 Blazor Server Circuit 之间共享会话令牌。
/// </summary>
internal sealed class ExpoTokenCache : IDisposable
{
    public const int DefaultSizeLimit = 20_000;
    private readonly MemoryCache _cache;

    public ExpoTokenCache(int sizeLimit = DefaultSizeLimit)
    {
        _cache = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = sizeLimit,
        });
    }

    public bool TryGet(string key, out UserToken? token)
    {
        return _cache.TryGetValue(key, out token);
    }

    public void Set(string key, UserToken token, TimeSpan? slidingExpiration = null, TimeSpan? absoluteExpiration = null)
    {
        using var entry = _cache.CreateEntry(key);
        entry.Value = token;
        entry.Size = 1;
        entry.SlidingExpiration = slidingExpiration ?? TimeSpan.FromDays(7);
        entry.AbsoluteExpirationRelativeToNow = absoluteExpiration ?? TimeSpan.FromDays(30);
    }

    public void Remove(string key)
    {
        _cache.Remove(key);
    }

    public void Dispose()
    {
        _cache.Dispose();
    }
}
