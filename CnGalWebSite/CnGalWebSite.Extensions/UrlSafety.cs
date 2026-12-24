#nullable enable
using System;
using System.Linq;

namespace CnGalWebSite.Extensions;

/// <summary>
/// URL output safety rules shared by server and UI projects.
/// This validates values before they are placed into href/src attributes; it is
/// intentionally stricter than <see cref="Uri.TryCreate(string?, UriKind, out Uri?)"/>,
/// which accepts javascript:, data:, vbscript: and other executable schemes.
/// </summary>
public static class UrlSafety
{
    /// <summary>
    /// Returns a value that is safe to emit as an href/src attribute, or null.
    /// Allowed values are absolute http(s) URLs and root-relative site paths.
    /// </summary>
    public static string? GetSafeHref(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var value = url.Trim();
        if (value.Any(char.IsControl))
        {
            return null;
        }

        if (IsRootRelativePath(value))
        {
            return value;
        }

        return TryCreateHttpUri(value, out _) ? value : null;
    }

    /// <summary>
    /// True only for absolute http(s) URLs. Root-relative paths are not external.
    /// </summary>
    public static bool IsExternalHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        return TryCreateHttpUri(url.Trim(), out _);
    }

    /// <summary>
    /// 校验站内回跳 URL：允许安全的站内相对路径（拒绝 //evil.com、/\evil.com）以及白名单域名下的绝对 http(s) URL。
    /// 非法或外部目标一律回退至 "/"。
    /// </summary>
    public static string GetSafeCnGalRedirectUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return url ?? "/";
        }

        var value = url.Trim();
        if (value.Any(char.IsControl))
        {
            return "/";
        }

        if (IsRootRelativePath(value))
        {
            return value;
        }

        if (TryCreateHttpUri(value, out var uri) && IsAllowedCnGalHost(uri.Host))
        {
            return value;
        }

        return "/";
    }

    private static bool IsAllowedCnGalHost(string host) =>
        host.Equals("www.cngal.org", StringComparison.OrdinalIgnoreCase)
        || host.Equals("app.cngal.org", StringComparison.OrdinalIgnoreCase)
        || host.Equals("m.cngal.org", StringComparison.OrdinalIgnoreCase)
        || host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    private static bool IsRootRelativePath(string value) =>
        value.StartsWith("/", StringComparison.Ordinal)
        && !value.StartsWith("//", StringComparison.Ordinal)
        && !value.StartsWith("/\\", StringComparison.Ordinal);

    private static bool TryCreateHttpUri(string value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
            && string.IsNullOrWhiteSpace(parsed.Host) is false)
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }
}
