using System.Net;
using System.Text;
using HtmlAgilityPack;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Examine;

public sealed record RecordBodyPreview(string Before, string After, string? BeforeMarkup, string? AfterMarkup, int? MarkupPosition);

public static class RecordHtmlDiff
{
    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"
    };

    // Project a single text diff onto two sanitized documents. Each side keeps its own
    // links, images and structure. Never splice tags from one document into the other.
    public static RecordBodyPreview Build(string before, string after, ref int count)
    {
        var left = new Body(before);
        var right = new Body(after);
        var segments = RecordTextDiff.Build(left.Text, right.Text, normalizeLineEndings: false);
        var (oldMarkup, newMarkup) = CompareMarkup(left, right, segments, before, after);
        int? markupPosition = oldMarkup is not null ? ++count : null;
        var diff = RecordHighlights.Index(segments, ref count);
        return new(left.Render(diff, true), right.Render(diff, false), oldMarkup, newMarkup, markupPosition);
    }

    private static (string? Before, string? After) CompareMarkup(
        Body left, Body right, IReadOnlyList<RecordTextSegment> segments, string beforeHtml, string afterHtml)
    {
        var anchorSegments = RefineForAnchors(segments);
        var leftAnchors = BuildAnchors(left.Text.Length, anchorSegments, before: true);
        var rightAnchors = BuildAnchors(right.Text.Length, anchorSegments, before: false);
        var a = left.Markers.Select(m => new AnchoredMarker(leftAnchors[m.TextOffset], m.TextOffset, m.Tag)).ToList();
        var b = right.Markers.Select(m => new AnchoredMarker(rightAnchors[m.TextOffset], m.TextOffset, m.Tag)).ToList();

        var start = 0;
        while (start < a.Count && start < b.Count && a[start].SameAs(b[start])) start++;
        var end = 0;
        while (end < a.Count - start && end < b.Count - start && a[^(end + 1)].SameAs(b[^(end + 1)])) end++;

        if (start + end == a.Count && start + end == b.Count)
        {
            return left.Text == right.Text && beforeHtml != afterHtml
                ? ("排版或源码发生变化", "排版或源码发生变化")
                : (null, null);
        }

        var leftSlice = a.GetRange(start, a.Count - start - end);
        var rightSlice = b.GetRange(start, b.Count - start - end);
        var leftTags = string.Join(" ", leftSlice.Select(m => m.Tag));
        var rightTags = string.Join(" ", rightSlice.Select(m => m.Tag));
        if (leftTags != rightTags)
        {
            return (leftTags, rightTags);
        }

        return (FormatWithContext(left.Text, leftSlice), FormatWithContext(right.Text, rightSlice));
    }

    private static IReadOnlyList<RecordTextSegment> RefineForAnchors(IReadOnlyList<RecordTextSegment> segments)
    {
        var refined = new List<RecordTextSegment>(segments.Count);
        var removed = new StringBuilder();
        var added = new StringBuilder();

        foreach (var segment in segments)
        {
            if (segment.Change == RecordTextChangeKind.Removed)
            {
                removed.Append(segment.Text);
            }
            else if (segment.Change == RecordTextChangeKind.Added)
            {
                added.Append(segment.Text);
            }
            else
            {
                Flush();
                refined.Add(segment);
            }
        }
        Flush();
        return refined;

        void Flush()
        {
            if (removed.Length == 0 && added.Length == 0) return;
            if (removed.Length > 0 && added.Length > 0)
            {
                RefineReplacement(refined, removed.ToString().AsSpan(), added.ToString().AsSpan());
            }
            else if (removed.Length > 0)
            {
                refined.Add(new(removed.ToString(), RecordTextChangeKind.Removed));
            }
            else
            {
                refined.Add(new(added.ToString(), RecordTextChangeKind.Added));
            }
            removed.Clear();
            added.Clear();
        }
    }

    private static void RefineReplacement(List<RecordTextSegment> output, ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var prefix = 0;
        var limit = Math.Min(left.Length, right.Length);
        while (prefix < limit && left[prefix] == right[prefix]) prefix++;
        if (prefix > 0 && char.IsHighSurrogate(left[prefix - 1])) prefix--;
        if (prefix > 0) output.Add(new(left[..prefix].ToString(), RecordTextChangeKind.Unchanged));

        var leftRem = left[prefix..];
        var rightRem = right[prefix..];

        var suffix = 0;
        var suffixLimit = Math.Min(leftRem.Length, rightRem.Length);
        while (suffix < suffixLimit && leftRem[^(suffix + 1)] == rightRem[^(suffix + 1)]) suffix++;
        if (suffix > 0 && char.IsLowSurrogate(leftRem[^suffix])) suffix--;

        var midLeft = leftRem[..^suffix];
        var midRight = rightRem[..^suffix];

        if (midLeft.Length >= 2 && midRight.Length >= 2 && (long)midLeft.Length * midRight.Length <= 65_536)
        {
            var (bestLeft, bestRight, bestLen) = FindLongestCommonSubstring(midLeft, midRight);
            if (bestLen >= 2)
            {
                RefineReplacement(output, midLeft[..bestLeft], midRight[..bestRight]);
                output.Add(new(midLeft.Slice(bestLeft, bestLen).ToString(), RecordTextChangeKind.Unchanged));
                RefineReplacement(output, midLeft[(bestLeft + bestLen)..], midRight[(bestRight + bestLen)..]);
                if (suffix > 0) output.Add(new(leftRem[^suffix..].ToString(), RecordTextChangeKind.Unchanged));
                return;
            }
        }

        if (midLeft.Length > 0) output.Add(new(midLeft.ToString(), RecordTextChangeKind.Removed));
        if (midRight.Length > 0) output.Add(new(midRight.ToString(), RecordTextChangeKind.Added));
        if (suffix > 0) output.Add(new(leftRem[^suffix..].ToString(), RecordTextChangeKind.Unchanged));
    }

    private static (int LeftStart, int RightStart, int Length) FindLongestCommonSubstring(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var prev = new int[right.Length + 1];
        var curr = new int[right.Length + 1];
        var bestLen = 0;
        var bestLeftEnd = 0;
        var bestRightEnd = 0;

        for (var i = 1; i <= left.Length; i++)
        {
            Array.Clear(curr);
            for (var j = 1; j <= right.Length; j++)
            {
                if (left[i - 1] != right[j - 1]) continue;
                var len = prev[j - 1] + 1;
                curr[j] = len;
                if (len > bestLen)
                {
                    bestLen = len;
                    bestLeftEnd = i;
                    bestRightEnd = j;
                }
            }
            (prev, curr) = (curr, prev);
        }

        var leftStart = bestLeftEnd - bestLen;
        var rightStart = bestRightEnd - bestLen;
        if (bestLen > 0 && char.IsLowSurrogate(left[leftStart]))
        {
            leftStart++;
            rightStart++;
            bestLen--;
        }
        if (bestLen > 0 && char.IsHighSurrogate(left[leftStart + bestLen - 1]))
        {
            bestLen--;
        }

        return (leftStart, rightStart, bestLen);
    }

    private static int[] BuildAnchors(int textLength, IReadOnlyList<RecordTextSegment> segments, bool before)
    {
        var anchors = new int[textLength + 1];
        var pos = 0;
        var unchanged = 0;
        var omit = before ? RecordTextChangeKind.Added : RecordTextChangeKind.Removed;
        foreach (var segment in segments)
        {
            if (segment.Change == omit) continue;
            if (segment.Change == RecordTextChangeKind.Unchanged)
            {
                for (var i = 0; i < segment.Text.Length; i++)
                {
                    anchors[pos++] = unchanged++;
                }
            }
            else
            {
                for (var i = 0; i < segment.Text.Length; i++)
                {
                    anchors[pos++] = unchanged;
                }
            }
        }
        anchors[pos] = unchanged;
        return anchors;
    }

    private static string FormatWithContext(string text, IReadOnlyList<AnchoredMarker> slice)
    {
        if (slice.Count == 0) return string.Empty;
        const int edgeContext = 8;
        const int middleContext = 16;
        var buffer = new StringBuilder();
        var first = slice[0].TextOffset;
        if (first > 0)
        {
            var leadStart = Math.Max(0, first - edgeContext);
            if (leadStart > 0) buffer.Append('…');
            buffer.Append(text, leadStart, first - leadStart);
        }

        for (var i = 0; i < slice.Count; i++)
        {
            if (i > 0)
            {
                var prev = slice[i - 1].TextOffset;
                var curr = slice[i].TextOffset;
                var gap = curr - prev;
                if (gap <= middleContext)
                {
                    buffer.Append(text, prev, gap);
                }
                else
                {
                    buffer.Append(text, prev, edgeContext);
                    buffer.Append('…');
                    buffer.Append(text, curr - edgeContext, edgeContext);
                }
            }
            buffer.Append(slice[i].Tag);
        }

        var last = slice[^1].TextOffset;
        if (last < text.Length)
        {
            var trailLength = Math.Min(edgeContext, text.Length - last);
            buffer.Append(text, last, trailLength);
            if (last + trailLength < text.Length) buffer.Append('…');
        }

        return buffer.ToString();
    }

    private readonly record struct TagMarker(int TextOffset, string Tag);

    private readonly record struct AnchoredMarker(int Anchor, int TextOffset, string Tag)
    {
        public bool SameAs(AnchoredMarker other) => Anchor == other.Anchor && Tag == other.Tag;
    }

    private sealed class Body
    {
        private readonly string _html;
        private readonly List<(int Start, int Length, string Text)> _nodes = [];
        public string Text { get; }
        public List<TagMarker> Markers { get; } = [];

        public Body(string html)
        {
            _html = html;
            var document = new HtmlDocument();
            document.LoadHtml(html);
            var text = new StringBuilder();
            Walk(document.DocumentNode, text);
            Text = text.ToString();
        }

        private void Walk(HtmlNode node, StringBuilder text)
        {
            if (node is HtmlTextNode value && value.OuterLength > 0)
            {
                var decoded = WebUtility.HtmlDecode(value.Text);
                _nodes.Add((value.OuterStartIndex, value.OuterLength, decoded));
                text.Append(decoded);
                return;
            }

            if (node.NodeType == HtmlNodeType.Element)
            {
                var attributes = string.Concat(node.Attributes.Select(a => $" {a.Name}=\"{HtmlEntity.DeEntitize(a.Value)}\""));
                Markers.Add(new(text.Length, $"<{node.Name}{attributes}>"));
                foreach (var child in node.ChildNodes) Walk(child, text);
                if (!VoidTags.Contains(node.Name))
                {
                    Markers.Add(new(text.Length, $"</{node.Name}>"));
                }
                return;
            }

            foreach (var child in node.ChildNodes) Walk(child, text);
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
