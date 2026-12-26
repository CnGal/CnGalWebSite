namespace CnGalWebSite.MainSite.Shared.Services;

internal static class PageTitles
{
    public static string Detail(string kind, string? name, int? statusCode) => statusCode switch
    {
        404 => $"{kind}不存在",
        401 or 403 => $"无权查看{kind}",
        not null => $"{kind}加载失败",
        _ when string.IsNullOrWhiteSpace(name) => $"{kind}详情",
        _ => $"{name.Trim()} - {kind}"
    };
}
