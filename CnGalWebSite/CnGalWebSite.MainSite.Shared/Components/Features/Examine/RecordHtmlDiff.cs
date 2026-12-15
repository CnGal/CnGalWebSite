using System.Net;
using System.Text;
using HtmlAgilityPack;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Examine;

public sealed record RecordBodyPreview(string Before, string After, string? BeforeMarkup, string? AfterMarkup, int? MarkupPosition);

public static class RecordHtmlDiff
{
    // Project a single text diff onto two sanitized documents. Each side keeps its own
    // links, images and structure. Never splice tags from one document into the other.
    public static RecordBodyPreview Build(string before, string after, ref int count)
    {
        var left = new Body(before);
        var right = new Body(after);
        var a = left.Tags;
        var b = right.Tags;
        var start = 0;
        while (start < a.Count && start < b.Count && a[start] == b[start]) start++;
        var end = 0;
        while (end < a.Count - start && end < b.Count - start && a[^(end + 1)] == b[^(end + 1)]) end++;
        string? Markup(List<string> tags) => start + end != a.Count || start + end != b.Count
            ? string.Join(" ", tags.GetRange(start, tags.Count - start - end))
            : left.Text == right.Text && before != after ? "排版或源码发生变化" : null;
        var oldMarkup = Markup(a);
        int? markupPosition = oldMarkup is not null ? ++count : null;
        var diff = RecordHighlights.Index(RecordTextDiff.Build(left.Text, right.Text, normalizeLineEndings: false), ref count);
        return new(left.Render(diff, true), right.Render(diff, false), oldMarkup, Markup(b), markupPosition);
    }

    private sealed class Body
    {
        private readonly string _html;
        private readonly List<(int Start, int Length, string Text)> _nodes = [];
        public string Text { get; }
        public List<string> Tags { get; } = [];

        public Body(string html)
        {
            _html = html;
            var document = new HtmlDocument();
            document.LoadHtml(html);
            var text = new StringBuilder();
            foreach (var node in document.DocumentNode.Descendants())
            {
                if (node is HtmlTextNode value && value.OuterLength > 0)
                {
                    var decoded = WebUtility.HtmlDecode(value.Text);
                    _nodes.Add((value.OuterStartIndex, value.OuterLength, decoded));
                    text.Append(decoded);
                }
                else if (node.NodeType == HtmlNodeType.Element)
                {
                    var attributes = string.Concat(node.Attributes.Select(a => $" {a.Name}=\"{HtmlEntity.DeEntitize(a.Value)}\""));
                    Tags.Add($"<{node.Name}{attributes}>");
                }
            }
            Text = text.ToString();
        }

        public string Render(RecordHighlights diff, bool before)
        {
            var omit = before ? RecordTextChangeKind.Added : RecordTextChangeKind.Removed;
            var tag = before ? "del" : "ins";
            var css = before ? "record-diff-deleted" : "record-diff-inserted";
            var buffer = new StringBuilder();
            var cursor = 0;
            var index = 0;
            var offset = 0;
            foreach (var node in _nodes)
            {
                buffer.Append(_html, cursor, node.Start - cursor);
                cursor = node.Start + node.Length;
                for (var pos = 0; pos < node.Text.Length;)
                {
                    while (diff.Segments[index].Change == omit) index++;
                    var segment = diff.Segments[index];
                    var length = Math.Min(node.Text.Length - pos, segment.Text.Length - offset);
                    var mark = segment.Change != RecordTextChangeKind.Unchanged;
                    if (mark) buffer.Append($"<{tag} class=\"{css}\" data-diff-pos=\"{diff.Positions[index]}\">");
                    buffer.Append(WebUtility.HtmlEncode(node.Text.Substring(pos, length)));
                    if (mark) buffer.Append($"</{tag}>");
                    pos += length;
                    offset += length;
                    if (offset == segment.Text.Length) { offset = 0; index++; }
                }
            }
            return buffer.Append(_html, cursor, _html.Length - cursor).ToString();
        }
    }
}
