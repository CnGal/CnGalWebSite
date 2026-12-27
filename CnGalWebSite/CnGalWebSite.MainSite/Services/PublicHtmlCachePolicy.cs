using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.SDK.MainSite;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CnGalWebSite.MainSite.Services;

internal static class PublicHtmlCachePolicy
{
    public static string GetCacheControl(HttpContext context)
    {
        if (!CanShare(context))
            return "private, no-store";

        // Only successful public detail pages get a longer shared lifetime.
        var seconds = context.Request.Path.Value?.TrimEnd('/').ToLowerInvariant().Split('/') switch
        {
            ["", "entries", "index", var id] when int.TryParse(id, out _) => 1800,
            ["", "articles" or "videos", "index", var id] when long.TryParse(id, out _) => 1800,
            ["", "tags", "index", var id] when int.TryParse(id, out _) => 600,
            _ => 300
        };
        return $"public, s-maxage={seconds}, max-age=0, must-revalidate";
    }

    private static bool CanShare(HttpContext context)
    {
        return context.RequestServices.GetRequiredService<PageResponseState>().Ready == true
            && HttpMethods.IsGet(context.Request.Method)
            && context.Response.StatusCode == 200
            && context.User.Identity?.IsAuthenticated != true
            && !context.Request.Headers.ContainsKey("Authorization")
            && !context.Response.Headers.ContainsKey("Set-Cookie")
            && !context.Request.Query.ContainsKey(MiniModeConstants.QueryParameterName)
            && context.Request.Cookies.Keys.All(IsShareableCookie);
    }

    private static bool IsShareableCookie(string key)
    {
        // Never let a future allowlist addition override the ESA personalization boundary.
        if (MainSiteCookieNames.RequiresPrivateResponse(key))
            return false;

        return key is MainSiteCookieNames.Ui.AiGuide
            or MainSiteCookieNames.External.AcwTc or MainSiteCookieNames.External.CdnSecTc
            or MainSiteCookieNames.External.ClarityUser or MainSiteCookieNames.External.ClaritySession
            || string.Equals(key, MainSiteCookieNames.Ui.Theme, StringComparison.OrdinalIgnoreCase);
    }
}
