using System.Text.RegularExpressions;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Comment;

public sealed record CommentImageItem(string Alt, string Url);

public static partial class CommentLeadingImages
{
    [GeneratedRegex(@"\G\s*!\[(?<alt>[^\]\r\n]*)\]\((?<url>(?:https?://|/)[^\s)\r\n]+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingImageRegex();

    /// <summary>
    /// 提取文本开头连续的 Markdown 图片与剩余正文，正文之后的图片保持原样。
    /// </summary>
    public static (List<CommentImageItem> Images, string Body) Split(string? markdown)
    {
        var images = new List<CommentImageItem>();
        if (string.IsNullOrEmpty(markdown))
        {
            return (images, string.Empty);
        }

        var index = 0;
        while (index < markdown.Length)
        {
            var match = LeadingImageRegex().Match(markdown, index);
            if (!match.Success || match.Index != index)
            {
                break;
            }

            images.Add(new CommentImageItem(match.Groups["alt"].Value, match.Groups["url"].Value));
            index = match.Index + match.Length;
        }

        if (images.Count == 0)
        {
            return (images, markdown);
        }

        while (index < markdown.Length && markdown[index] is '\r' or '\n' or ' ' or '\t')
        {
            index++;
        }

        return (images, markdown[index..]);
    }

    public static string Compose(IReadOnlyList<CommentImageItem> images, string? body)
    {
        var text = body ?? string.Empty;
        if (images.Count == 0)
        {
            return text;
        }

        var prefix = string.Join("\n", images.Select(i => $"![{i.Alt}]({i.Url})"));
        return string.IsNullOrEmpty(text) ? prefix : $"{prefix}\n\n{text}";
    }
}
