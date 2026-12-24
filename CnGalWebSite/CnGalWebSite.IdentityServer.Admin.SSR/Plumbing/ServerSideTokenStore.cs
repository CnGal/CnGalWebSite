#nullable enable
using CnGalWebSite.Extensions;
using CnGalWebSite.IdentityServer.Admin.SSR.Models;
using CnGalWebSite.IdentityServer.Admin.SSR.Services;
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Plumbing;

/// <summary>
/// 基于 IdentityServer TokenAPI (MySQL) 的服务端令牌存储，适配 Duende.AccessTokenManagement v4。
/// </summary>
public class ServerSideTokenStore : IUserTokenStore
{
    private const string SessionClaimType = "urn:cngal:ids-admin:session";
    private readonly ITokenStoreService _tokenStoreService;
    private readonly IConfiguration _configuration;

    public ServerSideTokenStore(ITokenStoreService tokenStoreService, IConfiguration configuration)
    {
        _tokenStoreService = tokenStoreService;
        _configuration = configuration;
    }

    public async Task ClearTokenAsync(
        ClaimsPrincipal user,
        UserTokenRequestParameters? parameters = null,
        CancellationToken ct = default)
    {
        var key = GetSessionKey(user);
        if (key == null)
        {
            return;
        }

        await _tokenStoreService.DeleteAsync(key, ct);
    }

    public async Task<TokenResult<TokenForParameters>> GetTokenAsync(
        ClaimsPrincipal user,
        UserTokenRequestParameters? parameters = null,
        CancellationToken ct = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return TokenResult.Failure("User is not authenticated.");
        }

        var key = GetSessionKey(user);
        if (key == null)
        {
            return TokenResult.Failure("No token store session found.");
        }

        var value = await _tokenStoreService.GetAsync(key, ct);
        if (value == null || string.IsNullOrWhiteSpace(value.AccessToken))
        {
            return TokenResult.Failure("No stored token found for user.");
        }

        if (!AccessToken.TryParse(value.AccessToken, out var accessToken, out _))
        {
            return TokenResult.Failure("Stored access token is invalid.");
        }

        RefreshToken? refreshToken = null;
        if (!string.IsNullOrWhiteSpace(value.RefreshToken)
            && RefreshToken.TryParse(value.RefreshToken, out var parsedRefresh, out _))
        {
            refreshToken = parsedRefresh;
        }

        var clientIdRaw = _configuration["ClientId"];
        var clientId = !string.IsNullOrWhiteSpace(clientIdRaw) && ClientId.TryParse(clientIdRaw, out var parsedClientId, out _)
            ? parsedClientId.Value
            : ClientId.Parse("ids_admin");

        var userToken = new UserToken
        {
            AccessToken = accessToken.Value,
            AccessTokenType = AccessTokenType.ParseOrDefault("Bearer"),
            Expiration = value.Expiration ?? DateTimeOffset.MinValue,
            RefreshToken = refreshToken,
            ClientId = clientId,
        };

        var userRefresh = refreshToken.HasValue ? new UserRefreshToken(refreshToken.Value, null) : null;
        return TokenResult.Success(new TokenForParameters(userToken, userRefresh));
    }

    public async Task StoreTokenAsync(
        ClaimsPrincipal user,
        UserToken token,
        UserTokenRequestParameters? parameters = null,
        CancellationToken ct = default)
    {
        var key = GetSessionKey(user, create: true);
        if (key == null)
        {
            return;
        }

        await _tokenStoreService.SetAsync(new AppUserAccessToken
        {
            UserId = key,
            AccessToken = token.AccessToken.ToString(),
            RefreshToken = token.RefreshToken?.ToString(),
            Expiration = token.Expiration,
        }, ct);
    }

    // 首次存储发生在 TokenValidated 中，会话标识随本地 Cookie 保存。
    // 使用 TokenAPI 的字符串键隔离登录，旧 Cookie 需重新登录。
    private static string? GetSessionKey(ClaimsPrincipal? user, bool create = false)
    {
        var sub = user?.Claims.GetUserId();
        if (user?.Identity is not ClaimsIdentity { IsAuthenticated: true } identity || string.IsNullOrWhiteSpace(sub))
        {
            return null;
        }

        var session = identity.FindFirst(SessionClaimType)?.Value;
        if (string.IsNullOrWhiteSpace(session))
        {
            if (!create)
            {
                return null;
            }

            session = Guid.NewGuid().ToString("N");
            identity.AddClaim(new Claim(SessionClaimType, session));
        }

        return $"admin:{session}:{sub}";
    }
}
