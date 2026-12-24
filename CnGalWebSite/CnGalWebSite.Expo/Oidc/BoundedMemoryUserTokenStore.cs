#nullable enable
using CnGalWebSite.Extensions;
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Expo.Oidc;

/// <summary>
/// 面向 Blazor Server 的有界内存 IUserTokenStore。
/// 按独立会话标识（urn:cngal:expo:session / sid）隔离多设备登录，并对匿名用户优雅返回无令牌结果。
/// </summary>
internal sealed class BoundedMemoryUserTokenStore : IUserTokenStore
{
    public const string SessionClaimType = "urn:cngal:expo:session";

    private readonly ExpoTokenCache _cache;

    public BoundedMemoryUserTokenStore(ExpoTokenCache cache)
    {
        _cache = cache;
    }

    public Task ClearTokenAsync(
        ClaimsPrincipal user,
        UserTokenRequestParameters? parameters = null,
        CancellationToken ct = default)
    {
        var key = ResolveKey(user);
        if (!string.IsNullOrWhiteSpace(key))
        {
            _cache.Remove(key);
        }

        return Task.CompletedTask;
    }

    public Task<TokenResult<TokenForParameters>> GetTokenAsync(
        ClaimsPrincipal user,
        UserTokenRequestParameters? parameters = null,
        CancellationToken ct = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return Task.FromResult<TokenResult<TokenForParameters>>(TokenResult.Failure("User is not authenticated."));
        }

        var key = ResolveKey(user);
        if (string.IsNullOrWhiteSpace(key) || !_cache.TryGet(key, out var token) || token == null)
        {
            return Task.FromResult<TokenResult<TokenForParameters>>(TokenResult.Failure("No stored token found for session."));
        }

        var refresh = token.RefreshToken.HasValue
            ? new UserRefreshToken(token.RefreshToken.Value, token.DPoPJsonWebKey)
            : null;

        return Task.FromResult(TokenResult.Success(new TokenForParameters(token, refresh)));
    }

    public Task StoreTokenAsync(
        ClaimsPrincipal user,
        UserToken token,
        UserTokenRequestParameters? parameters = null,
        CancellationToken ct = default)
    {
        var key = ResolveKey(user);
        if (!string.IsNullOrWhiteSpace(key))
        {
            _cache.Set(key, token);
        }

        return Task.CompletedTask;
    }

    internal static string? ResolveKey(ClaimsPrincipal? user)
    {
        if (user == null)
        {
            return null;
        }

        var sessionId = user.FindFirst(SessionClaimType)?.Value;
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            return $"session:{sessionId}";
        }

        var sid = user.FindFirst("sid")?.Value;
        if (!string.IsNullOrWhiteSpace(sid))
        {
            return $"sid:{sid}";
        }

        var sub = user.Claims?.GetUserId();
        return string.IsNullOrWhiteSpace(sub) ? null : $"sub:{sub}";
    }
}
