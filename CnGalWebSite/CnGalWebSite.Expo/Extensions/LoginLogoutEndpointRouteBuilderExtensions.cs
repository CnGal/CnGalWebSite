#nullable enable
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace CnGalWebSite.Expo.Extensions;

internal static class LoginLogoutEndpointRouteBuilderExtensions
{
    internal static IEndpointConventionBuilder MapLoginAndLogout(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("");

        group.MapGet("/login", (string? returnUrl) => TypedResults.Challenge(GetAuthProperties(returnUrl)))
            .AllowAnonymous();

        // Sign out of the Cookie and OIDC handlers. If you do not sign out with the OIDC handler,
        // the user will automatically be signed back in the next time they visit a page that requires authentication
        // without being able to choose another account.
        group.MapPost("/logout", ([FromForm] string? returnUrl) => TypedResults.SignOut(GetAuthProperties(returnUrl),
            [CookieAuthenticationDefaults.AuthenticationScheme, "cngal"]));

        return group;
    }

    internal static AuthenticationProperties GetAuthProperties(string? returnUrl)
    {
        var properties = new AuthenticationProperties { RedirectUri = "/" };
        if (string.IsNullOrWhiteSpace(returnUrl) || returnUrl.Contains('\\') || returnUrl.Any(char.IsControl))
            return properties;

        // 客户端也会传入完整页面地址。先提取路径，再验证最终交给认证中间件的值。
        if (!returnUrl.StartsWith('/'))
        {
            if (!Uri.TryCreate(returnUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                return properties;

            returnUrl = uri.PathAndQuery;
        }

        if (RedirectHttpResult.IsLocalUrl(returnUrl))
            properties.RedirectUri = returnUrl;

        return properties;
    }
}
