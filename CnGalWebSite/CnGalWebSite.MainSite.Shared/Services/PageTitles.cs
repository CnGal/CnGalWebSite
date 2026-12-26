namespace CnGalWebSite.MainSite.Shared.Services;

internal static class PageTitles
{
    public static string Detail(string kind, string? title, int? statusCode) => statusCode switch
    {
        _ when !string.IsNullOrWhiteSpace(title) => title,
        404 => $"{kind}不存在",
        401 or 403 => $"无权查看{kind}",
        not null => $"{kind}加载失败",
        _ => $"{kind}详情"
    };
}
