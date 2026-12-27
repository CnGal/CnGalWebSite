namespace CnGalWebSite.MainSite.Shared.Components.Features.Comment;

public sealed record CommentImageItem(string Alt, string Url)
{
    public string PreviewUrl => CommentLeadingImages.UnescapeUrl(Url);
}

public static class CommentLeadingImages
{
    internal static string UnescapeUrl(string url)
    {
        if (!url.Contains('\\')) return url;
        var sb = new System.Text.StringBuilder(url.Length);
        for (var i = 0; i < url.Length; i++)
        {
            if (url[i] == '\\' && i + 1 < url.Length && url[i + 1] is '(' or ')' or '\\')
            {
                sb.Append(url[++i]);
            }
            else
            {
                sb.Append(url[i]);
            }
        }
        return sb.ToString();
    }
    private static bool TryReadLeadingImage(string markdown, int start, out CommentImageItem item, out int nextIndex)
    {
        item = default!;
        nextIndex = start;

        var i = start;
        while (i < markdown.Length && char.IsWhiteSpace(markdown[i]))
        {
            i++;
        }

        if (i + 1 >= markdown.Length || markdown[i] != '!' || markdown[i + 1] != '[')
        {
            return false;
        }

        var altStart = i + 2;
        var altEnd = altStart;
        while (altEnd < markdown.Length && markdown[altEnd] is not ']' and not '\r' and not '\n')
        {
            altEnd++;
        }

        if (altEnd + 1 >= markdown.Length || markdown[altEnd] != ']' || markdown[altEnd + 1] != '(')
        {
            return false;
        }

        var urlStart = altEnd + 2;
        var pos = urlStart;
        var depth = 1;
        while (pos < markdown.Length && depth > 0)
        {
            var ch = markdown[pos];
            if (ch == '\\' && pos + 1 < markdown.Length && markdown[pos + 1] is '(' or ')' or '\\')
            {
                pos += 2;
                continue;
            }
            if (char.IsWhiteSpace(ch))
            {
                return false;
            }
            if (ch == '(')
            {
                depth++;
            }
            else if (ch == ')')
            {
                depth--;
                if (depth == 0)
                {
                    break;
                }
            }
            pos++;
        }

        if (depth != 0 || pos == urlStart)
        {
            return false;
        }

        var url = markdown[urlStart..pos];
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("/", StringComparison.Ordinal))
        {
            return false;
        }

        item = new CommentImageItem(markdown[altStart..altEnd], url);
        nextIndex = pos + 1;
        return true;
    }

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
        while (index < markdown.Length && TryReadLeadingImage(markdown, index, out var item, out var nextIndex))
        {
            images.Add(item);
            index = nextIndex;
        }

        if (images.Count == 0)
        {
            return (images, markdown);
        }

        while (index < markdown.Length && markdown[index] is ' ' or '\t')
        {
            index++;
        }

        if (index < markdown.Length && markdown[index] is '\r' or '\n')
        {
            while (index < markdown.Length)
            {
                if (markdown[index] is '\r' or '\n')
                {
                    index++;
                    continue;
                }

                var lineStart = index;
                while (index < markdown.Length && markdown[index] is ' ' or '\t')
                {
                    index++;
                }

                if (index == markdown.Length || markdown[index] is '\r' or '\n')
                {
                    continue;
                }

                index = lineStart;
                break;
            }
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
