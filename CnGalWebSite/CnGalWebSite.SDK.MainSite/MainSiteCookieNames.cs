namespace CnGalWebSite.SDK.MainSite;

/// <summary>MainSite Cookie 名称契约。新增影响首屏渲染的偏好必须在 Ssr 中声明。</summary>
public static class MainSiteCookieNames
{
    public const string Authentication = "__Host-cngal-main-site";
    public const string SsrPrefix = "cg-ssr-";

    public static class Ssr
    {
        // 保留已有用户的偏好，ESA 对这两个旧名称单独绕过缓存。
        public const string AiContent = "cg-ai-content";
        public const string MiniMode = "cg-mini-mode";
    }

    public static class Ui
    {
        public const string Theme = "cg-theme";
        public const string AiGuide = "cg-ai-guide";
    }

    public static class External
    {
        public const string AcwTc = "acw_tc";
        public const string CdnSecTc = "cdn_sec_tc";
        public const string ClarityUser = "_clck";
        public const string ClaritySession = "_clsk";
    }

    public static bool RequiresPrivateResponse(string name) =>
        name.StartsWith(Authentication, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(SsrPrefix, StringComparison.OrdinalIgnoreCase)
        || name.Equals(Ssr.AiContent, StringComparison.OrdinalIgnoreCase)
        || name.Equals(Ssr.MiniMode, StringComparison.OrdinalIgnoreCase);
}
