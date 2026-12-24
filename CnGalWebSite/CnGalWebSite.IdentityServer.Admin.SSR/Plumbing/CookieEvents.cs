#nullable enable
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Plumbing;

public class CookieEvents : CookieAuthenticationEvents
{
    private readonly IUserTokenManager _tokenManager;
    private readonly IUserTokenStore _tokenStore;

    public CookieEvents(IUserTokenManager tokenManager, IUserTokenStore tokenStore)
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
