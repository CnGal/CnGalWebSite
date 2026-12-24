#nullable enable
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using System;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace CnGalWebSite.Expo.Oidc;

internal sealed class ExpoOidcEvents : OpenIdConnectEvents
{
    private readonly IUserTokenStore _tokenStore;
    private readonly IConfiguration _configuration;

    public ExpoOidcEvents(IUserTokenStore tokenStore, IConfiguration configuration)
    {
        _tokenStore = tokenStore;
        _configuration = configuration;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        if (context.Principal?.Identity is ClaimsIdentity identity
            && string.IsNullOrWhiteSpace(identity.FindFirst(BoundedMemoryUserTokenStore.SessionClaimType)?.Value))
        {
            var sessionId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            identity.AddClaim(new Claim(BoundedMemoryUserTokenStore.SessionClaimType, sessionId));
        }

        var response = context.TokenEndpointResponse;
        if (context.Principal != null && response != null && !string.IsNullOrWhiteSpace(response.AccessToken))
        {
            var expiresInSeconds = double.TryParse(
                response.ExpiresIn,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsedSeconds)
                ? parsedSeconds
                : 3600d;

            if (AccessToken.TryParse(response.AccessToken, out var accessToken, out _))
            {
                RefreshToken? refreshToken = null;
                if (!string.IsNullOrWhiteSpace(response.RefreshToken)
                    && RefreshToken.TryParse(response.RefreshToken, out var parsedRefresh, out _))
                {
                    refreshToken = parsedRefresh;
                }

                IdentityToken? idToken = null;
                if (!string.IsNullOrWhiteSpace(response.IdToken)
                    && IdentityToken.TryParse(response.IdToken, out var parsedIdToken, out _))
                {
                    idToken = parsedIdToken;
                }

                var clientIdRaw = _configuration["ClientId"];
                var clientId = !string.IsNullOrWhiteSpace(clientIdRaw) && ClientId.TryParse(clientIdRaw, out var parsedClientId, out _)
                    ? parsedClientId.Value
                    : ClientId.Parse("expo");

                var userToken = new UserToken
                {
                    AccessToken = accessToken.Value,
                    AccessTokenType = AccessTokenType.ParseOrDefault(response.TokenType ?? "Bearer"),
                    Expiration = DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds),
                    RefreshToken = refreshToken,
                    IdentityToken = idToken,
                    ClientId = clientId,
                    Scope = Scope.ParseOrDefault(response.Scope),
                };

                await _tokenStore.StoreTokenAsync(context.Principal, userToken, ct: context.HttpContext.RequestAborted);
            }

            // 仅在 Cookie 中保留 id_token 以支持 OIDC 登出 id_token_hint，避免 Cookie 膨胀
            if (!string.IsNullOrWhiteSpace(response.IdToken) && context.Properties != null)
            {
                context.Properties.StoreTokens(new[]
                {
                    new AuthenticationToken { Name = "id_token", Value = response.IdToken },
                });
            }
        }

        await base.TokenValidated(context);
    }
}

internal sealed class ExpoCookieEvents : CookieAuthenticationEvents
{
    private readonly IUserTokenManager _tokenManager;
    private readonly IUserTokenStore _tokenStore;

    public ExpoCookieEvents(IUserTokenManager tokenManager, IUserTokenStore tokenStore)
    {
        _tokenManager = tokenManager;
        _tokenStore = tokenStore;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (context.Principal?.Identity?.IsAuthenticated == true)
        {
            var tokenResult = await _tokenManager.GetAccessTokenAsync(
                context.Principal,
                ct: context.HttpContext.RequestAborted);
            if (!tokenResult.Succeeded)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }

        await base.ValidatePrincipal(context);
    }

    public override async Task SigningOut(CookieSigningOutContext context)
    {
        if (context.HttpContext.User?.Identity?.IsAuthenticated == true)
        {
            await _tokenStore.ClearTokenAsync(
                context.HttpContext.User,
                ct: context.HttpContext.RequestAborted);
        }

        await base.SigningOut(context);
    }
}
