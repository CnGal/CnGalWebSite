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
        var sub = user?.Claims?.GetUserId();
        if (string.IsNullOrWhiteSpace(sub))
        {
            return;
        }

        await _tokenStoreService.DeleteAsync(sub, ct);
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

        var sub = user.Claims?.GetUserId();
        if (string.IsNullOrWhiteSpace(sub))
        {
            return TokenResult.Failure("No subject claim found for user.");
        }

        var value = await _tokenStoreService.GetAsync(sub, ct);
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
        var sub = user?.Claims?.GetUserId();
        if (string.IsNullOrWhiteSpace(sub))
        {
            return;
        }

        await _tokenStoreService.SetAsync(new AppUserAccessToken
        {
            UserId = sub,
            AccessToken = token.AccessToken.ToString(),
            RefreshToken = token.RefreshToken?.ToString(),
            Expiration = token.Expiration,
        }, ct);
    }
}
