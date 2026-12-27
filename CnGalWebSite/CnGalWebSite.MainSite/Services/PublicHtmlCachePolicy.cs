using CnGalWebSite.MainSite.Shared.Services;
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
        // The theme, AI guide dismissal, ESA security and Clarity analytics cookies do not change the rendered HTML.
        // MiniMode changes the SSR output and must never enter a shared cache.
        return context.RequestServices.GetRequiredService<PageResponseState>().Ready == true
            && HttpMethods.IsGet(context.Request.Method)
            && context.Response.StatusCode == 200
            && context.User.Identity?.IsAuthenticated != true
            && !context.Request.Headers.ContainsKey("Authorization")
            && !context.Response.Headers.ContainsKey("Set-Cookie")
            && !context.Request.Cookies.ContainsKey(MiniModeConstants.CookieName)
            && !context.Request.Query.ContainsKey(MiniModeConstants.QueryParameterName)
            && context.Request.Cookies.Keys.All(key =>
                key is "cg-ai-guide" or "acw_tc" or "cdn_sec_tc" or "_clck" or "_clsk"
                || string.Equals(key, ThemeConstants.CookieName, StringComparison.OrdinalIgnoreCase));
    }
}
