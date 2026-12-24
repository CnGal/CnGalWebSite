using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.DataModel.Model;
using Markdig;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Application.BackUpArchives;

/// <summary>仅控制站点地图收录，不改变内容的访问权限、站内搜索或展示。</summary>
internal static class SitemapContent
{
    // 本站短动态筛选参数。长文直接保留，避免将所有正文拉到应用层。
    private const int MaxMarkdownLengthToInspect = 4096;
    private const int MinimumNewsTextLength = 32;

    private static readonly Regex NonArticleText = new(
        @"https?://[^\s<>，。！？；、）】」]+|通过百度网盘分享的文件[：:]\s*[^\s，。]*|" +
        @"复制这段内容打开「百度网盘APP\s*即可获取」|提取码[：:]\s*[a-z0-9]{4}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    // 即使篇幅很短，带明确日期的发行消息也有独立的信息价值。
    private static readonly Regex ReleaseDate = new(
        @"[0-9]{1,2}月[0-9]{1,2}日|[0-9]{4}[-./][0-9]{1,2}[-./][0-9]{1,2}",
        RegexOptions.NonBacktracking);

    internal static IQueryable<Tag> GetTags(IQueryable<Tag> tags)
    {
        return tags.Where(tag => !tag.IsHidden && !string.IsNullOrWhiteSpace(tag.Name)
            && (!string.IsNullOrWhiteSpace(tag.BriefIntroduction)
                || tag.Entries.Any(entry => !entry.IsHidden && !string.IsNullOrWhiteSpace(entry.Name))
                || tag.InverseParentCodeNavigation.Any(child => !child.IsHidden && !string.IsNullOrWhiteSpace(child.Name))));
    }

    internal sealed record ArticleCandidate(long Id, DateTime LastEditTime, string ShortNews, string Introduction);

    // 在数据库中投影短动态，避免读取长正文。null 表示免筛，空串表示需要检查但没有正文。
    internal static IQueryable<ArticleCandidate> GetArticleCandidates(IQueryable<Article> articles)
    {
        return
            from article in articles
            where !article.IsHidden && !string.IsNullOrWhiteSpace(article.Name)
            let inspect = article.Type == ArticleType.News && !article.IsCreatedByCurrentUser
                && !string.IsNullOrWhiteSpace(article.OriginalLink)
                && (article.MainPage == null || article.MainPage.Length <= MaxMarkdownLengthToInspect)
            select new ArticleCandidate(
                article.Id,
                article.LastEditTime,
                inspect ? article.MainPage ?? string.Empty : null,
                inspect ? article.BriefIntroduction : null);
    }

    internal static async Task<List<(long Id, DateTime LastEditTime)>> GetArticlesAsync(IQueryable<Article> articles)
    {
        var results = new List<(long Id, DateTime LastEditTime)>();
        await foreach (var item in GetArticleCandidates(articles).AsAsyncEnumerable())
        {
            // 独立简介也可能承载完整信息，不与正文累加以免重复计数。
            if (item.ShortNews == null || HasNewsText(item.ShortNews)
                || (item.Introduction != item.ShortNews && HasNewsText(item.Introduction)))
            {
                results.Add((item.Id, item.LastEditTime));
            }
        }
        return results;
    }

    private static bool HasNewsText(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return false;
        }

        var plainText = Markdown.ToPlainText(markdown, AppHelper.DefaultMarkdownPipeline);
        var text = NonArticleText.Replace(WebUtility.HtmlDecode(plainText), " ");
        return text.Count(char.IsLetterOrDigit) >= MinimumNewsTextLength
            || (ReleaseDate.IsMatch(text) && (text.Contains("发售") || text.Contains("延期") || text.Contains("上线")));
    }
}
