using CnGalWebSite.DataModel.Model;
using HtmlAgilityPack;
using System.Net;
using System.Text;

namespace CnGalWebSite.MainSite.Shared.Services;

public static class ArticleIntroduction
{
    // 仅去掉动态详情页上重复显示的简介，原始简介仍用于列表、编辑和页面元数据。
    public static string ForDisplay(ArticleType type, string? introduction, string? bodyHtml)
    {
        if (type != ArticleType.News || string.IsNullOrWhiteSpace(introduction) || string.IsNullOrWhiteSpace(bodyHtml))
        {
            return introduction ?? string.Empty;
        }

        var document = new HtmlDocument();
        document.LoadHtml(bodyHtml);
        var body = new StringBuilder();
        AppendVisibleText(document.DocumentNode, body);
        return Words(body.ToString()).SequenceEqual(Words(introduction)) ? string.Empty : introduction;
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

    private static string[] Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
