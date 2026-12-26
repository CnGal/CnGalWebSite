using CnGalWebSite.MainSite.Shared.Services;

namespace CnGalWebSite.MainSite.Services;

internal static class PublicHtmlCachePolicy
{
    public static bool CanShare(HttpContext context)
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
