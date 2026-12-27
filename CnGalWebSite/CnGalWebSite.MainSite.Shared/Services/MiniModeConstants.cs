using CnGalWebSite.SDK.MainSite;

namespace CnGalWebSite.MainSite.Shared.Services;

/// <summary>
/// 迷你模式持久化相关常量
/// </summary>
public static class MiniModeConstants
{
    public const string CookieName = MainSiteCookieNames.Ssr.MiniMode;
    public const string CookieValue = "true";
    public const string LegacyStorageKey = "IsMiniMode";
    public const string QueryParameterName = "ref";
    public const string QueryParameterValue = "gov";
}
