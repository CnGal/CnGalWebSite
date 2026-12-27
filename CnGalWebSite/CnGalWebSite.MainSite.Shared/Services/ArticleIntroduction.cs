using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using HtmlAgilityPack;
using System.Net;
using System.Text;

namespace CnGalWebSite.MainSite.Shared.Services;

public static class ArticleIntroduction
{
    public static string ForDisplay(ArticleType type, string? introduction, string? bodyHtml) =>
        ForDisplay(type, introduction, bodyHtml, null).Introduction;

    // 只调整详情页显示，列表、编辑和页面元数据仍使用原始简介。
    public static (string Introduction, string BodyHtml) ForDisplay(
        ArticleType type, string? introduction, string? bodyHtml, string? originalLink)
    {
        var original = (introduction ?? string.Empty, bodyHtml ?? string.Empty);
        if (type != ArticleType.News || string.IsNullOrWhiteSpace(introduction) || string.IsNullOrWhiteSpace(bodyHtml))
            return original;

        var document = new HtmlDocument();
        document.LoadHtml(bodyHtml);
        var body = new StringBuilder();
        AppendVisibleText(document.DocumentNode, body);
        var heyBox = Uri.TryCreate(originalLink, UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "http"
            && (uri.Host == "xiaoheihe.cn" || uri.Host.EndsWith(".xiaoheihe.cn", StringComparison.OrdinalIgnoreCase));
        var visibleText = body.ToString();
        var text = heyBox && !introduction.Contains("[cube_", StringComparison.Ordinal)
            ? HeyBoxText.RemoveEmojiMarkers(visibleText)
            : visibleText;

        // 按原始位置匹配，避免用去掉空白后的长度切割简介。
        using var intro = Characters(introduction, heyBox).GetEnumerator();
        var end = 0;
        foreach (var (value, _) in Characters(text, heyBox))
        {
            if (!intro.MoveNext() || intro.Current.Value != value) return original;
            end = intro.Current.End;
        }
        if (end == 0) return original;
        if (!intro.MoveNext()) return (string.Empty, bodyHtml);

        // 小黑盒部分存档只有一段节选和图片。保留原链接和图片，
        // 将简介独有的后文以纯文本接回节选末尾。其他结构不猜测插入点。
        if (!heyBox) return original;
        var paragraph = document.DocumentNode.Element("p");
        if (paragraph?.EndNode is not { StreamPosition: >= 0 } close
            || document.DocumentNode.Descendants("img").FirstOrDefault() is not { } image
            || image.StreamPosition <= close.StreamPosition
            || !bodyHtml.AsSpan(close.StreamPosition).StartsWith("</p>", StringComparison.OrdinalIgnoreCase))
            return original;

        var firstText = new StringBuilder();
        AppendVisibleText(paragraph, firstText);
        if (firstText.ToString().Trim() != visibleText.Trim()) return original;

        var tail = WebUtility.HtmlEncode(introduction[end..]).ReplaceLineEndings("<br>");
        return (string.Empty, bodyHtml.Insert(close.StreamPosition, tail));
    }

    // 相邻段落要分隔，行内加粗、链接等标签则不能把连续的词拆开。
    private static void AppendVisibleText(HtmlNode node, StringBuilder body)
    {
        if (node is HtmlTextNode text)
        {
            body.Append(WebUtility.HtmlDecode(text.Text));
            return;
        }
        if (node.Name is "script" or "style" or "template" or "noscript") return;

        var block = node.Name is "br" or "p" or "div" or "li" or "blockquote" or "pre" or "hr"
            or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "td" or "th" or "figcaption";
        if (block) body.Append(' ');
        foreach (var child in node.ChildNodes)
            AppendVisibleText(child, body);
        if (block) body.Append(' ');
    }

    // 忽略中文换段和相邻小黑盒 @ 链接之间的空白，保留英文单词边界。
    private static IEnumerable<(char Value, int End)> Characters(string text, bool heyBox)
    {
        static bool IsChinese(char c) => c is >= '\u3400' and <= '\u9fff' or >= '\u3000' and <= '\u303f'
            or '，' or '！' or '？' or '；' or '：' or '（' or '）' or '“' or '”';

        for (var i = 0; i < text.Length;)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                yield return (text[i], i + 1);
                i++;
                continue;
            }

            var start = i;
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (start > 0 && i < text.Length && !IsChinese(text[start - 1]) && !IsChinese(text[i])
                && !(heyBox && text[i] == '@'))
                yield return (' ', i);
        }
    }
}
