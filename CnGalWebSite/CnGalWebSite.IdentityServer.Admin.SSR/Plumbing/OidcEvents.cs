#nullable enable
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Plumbing;

public class OidcEvents : OpenIdConnectEvents
{
    private readonly IUserTokenStore _store;
    private readonly IConfiguration _configuration;

    public OidcEvents(IUserTokenStore store, IConfiguration configuration)
    {
        _store = store;
        _configuration = configuration;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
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
                    : ClientId.Parse("ids_admin");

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

                await _store.StoreTokenAsync(context.Principal, userToken, ct: context.HttpContext.RequestAborted);
            }

            // 仅在 Cookie 中保留 id_token 以支持 OIDC 登出 id_token_hint，避免将 access/refresh token 写入 Cookie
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

    public override Task UserInformationReceived(UserInformationReceivedContext context)
    {
        if (context.Principal?.Identity is ClaimsIdentity claimsIdentity
            && context.User.RootElement.TryGetProperty("role", out var roleElement))
        {
            var existingRoles = new HashSet<string>(
                claimsIdentity.FindAll("role").Select(c => c.Value),
                StringComparer.Ordinal);

            if (roleElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in roleElement.EnumerateArray())
                {
                    var role = item.GetString();
                    if (!string.IsNullOrWhiteSpace(role) && existingRoles.Add(role))
                    {
                        claimsIdentity.AddClaim(new Claim("role", role));
                    }
                }
            }
            else if (roleElement.ValueKind == JsonValueKind.String)
            {
                var role = roleElement.GetString();
                if (!string.IsNullOrWhiteSpace(role) && existingRoles.Add(role))
                {
                    claimsIdentity.AddClaim(new Claim("role", role));
                }
            }
        }

        return base.UserInformationReceived(context);
    }
}
