using CnGalWebSite.SDK.MainSite.Models;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Examine;

public sealed record RecordChangeGroup(string Title, IReadOnlyList<RecordChangeRow> Rows);

public sealed record RecordField(string Label, string? Before, string? After, RecordHighlights? Highlights, bool IsLink);

// Each replacement has one navigation target shared by the deletion and insertion.
public sealed record RecordHighlights(IReadOnlyList<RecordTextSegment> Segments, int[] Positions)
{
    public static RecordHighlights Index(IReadOnlyList<RecordTextSegment> segments, ref int next)
    {
        var positions = new int[segments.Count];
        for (var i = 0; i < segments.Count; i++)
        {
            if (segments[i].Change == RecordTextChangeKind.Unchanged) continue;
            if (i == 0 || segments[i - 1].Change == RecordTextChangeKind.Unchanged) next++;
            positions[i] = next;
        }
        return new(segments, positions);
    }
}

public sealed class RecordChangeRow
{
    public RecordDiffItem Diff { get; }
    public string Title { get; }
    public RecordHighlights? Text { get; }
    public RecordBodyPreview? Body { get; }
    public List<RecordField> Fields { get; } = [];
    public bool SeparateUrl { get; }
    public string Display(RecordPreviewItem item) => SeparateUrl && item.Url == RecordPresentation.Display(item)
        ? "" : RecordPresentation.Display(item);
    public bool Compact { get; }
    public IReadOnlyList<RecordPreviewItem>? AddedRelations { get; private init; }
    public int ItemCount => AddedRelations?.Count ?? 1;
    public int PlaceCount { get; }
    public string Kind => Diff.Change.ToString().ToLowerInvariant();
    public static string Caption(RecordChangeKind change) => change switch
    {
        RecordChangeKind.Added => "新增",
        RecordChangeKind.Removed => "删除",
        RecordChangeKind.Modified => "修改",
        RecordChangeKind.Submission => "提交",
        _ => "待确认"
    };

    public static IReadOnlyList<RecordChangeGroup> Groups(RecordDiff diff) =>
        diff.Items.Where(item => item.Changed).GroupBy(item => item.Item.Group).Select(group =>
        {
            static string? MergeableRelationTitle(RecordDiffItem item) =>
                item is { Change: RecordChangeKind.Added, Item.Kind: RecordPreviewKind.Relation, Item.Properties.Count: 0 }
                    ? RelationTitle(item.Item) : null;

            var totals = group.Where(item => MergeableRelationTitle(item) is null)
                .CountBy(item => item.Item.Label).ToDictionary();
            var numbers = new Dictionary<string, int>();
            var rows = new List<RecordChangeRow>();
            List<RecordPreviewItem>? additions = null;
            foreach (var item in group)
            {
                // 只合并相邻的同类新增关联，保留原顺序、重复项和每个对象的链接。
                if (MergeableRelationTitle(item) is { } title)
                {
                    if (additions is null || RelationTitle(additions[0]) != title)
                    {
                        additions = [];
                        rows.Add(new(item, null) { AddedRelations = additions });
                    }
                    additions.Add(item.Item);
                    continue;
                }

                additions = null;
                var label = item.Item.Label;
                var number = numbers[label] = numbers.GetValueOrDefault(label) + 1;
                rows.Add(new(item, totals[label] > 1 ? number : null));
            }
            return new RecordChangeGroup(group.Key, rows);
        }).ToList();

    private static string? RelationTitle(RecordPreviewItem item) => item.Value.Split(':', 2)[0] switch
    {
        "entry" => "词条", "article" => "文章", "video" => "视频", "tag" => "标签",
        "periphery" => "周边", "user" => "用户", _ => null
    };

    private RecordChangeRow(RecordDiffItem diff, int? occurrence)
    {
        Diff = diff;
        var item = diff.Item;
        var before = diff.Before;
        var after = diff.After;
        var modified = diff.Change == RecordChangeKind.Modified;
        var count = 0;
        var labelChanged = modified && before!.Label != after!.Label;
        var title = item.Kind switch
        {
            RecordPreviewKind.Relation => RelationTitle(item) ?? "关联内容",
            RecordPreviewKind.Image when labelChanged => "图片",
            RecordPreviewKind.Audio when labelChanged => "音频",
            _ => item.Label == RecordPresentation.Display(item) ? "" : item.Label
        };
        Title = (title == item.Group ? "" : title) + (occurrence.HasValue ? $" #{occurrence}" : "");

        SeparateUrl = item.Kind == RecordPreviewKind.Link &&
            (before is not null && (before.Url ?? before.Value) != RecordPresentation.Display(before)
            || after is not null && (after.Url ?? after.Value) != RecordPresentation.Display(after));
        if (modified)
        {
            var oldText = Display(before!);
            var newText = Display(after!);
            if (item.Kind == RecordPreviewKind.Body)
                Body = RecordHtmlDiff.Build(before!.Html ?? before.Value, after!.Html ?? after.Value, ref count);
            else if (item.Kind is RecordPreviewKind.Text or RecordPreviewKind.Link or RecordPreviewKind.Relation)
                Text = Highlight(oldText, newText);

            if (labelChanged && item.Kind is RecordPreviewKind.Image or RecordPreviewKind.Audio)
                Add(item.Kind == RecordPreviewKind.Image ? "说明" : "名称", before!.Label, after!.Label);
        }

        if (item.Kind is RecordPreviewKind.Link or RecordPreviewKind.Audio or RecordPreviewKind.Image)
        {
            var oldUrl = before?.Url ?? before?.Value;
            var newUrl = after?.Url ?? after?.Value;
            if (item.Kind == RecordPreviewKind.Link)
            {
                if (SeparateUrl) Add("目标地址", oldUrl, newUrl, isLink: true);
            }
            else if (modified && oldUrl != newUrl) Add("文件地址", oldUrl, newUrl);
        }

        var oldProperties = (before?.Properties ?? []).ToLookup(p => p.Key);
        var newProperties = (after?.Properties ?? []).ToLookup(p => p.Key);
        foreach (var key in oldProperties.Concat(newProperties).Select(group => group.Key).Distinct())
        {
            if (item.Kind == RecordPreviewKind.Audio && key == "Name"
                || item.Kind == RecordPreviewKind.Image && key == "Note" && labelChanged) continue;
            var old = oldProperties[key].FirstOrDefault();
            var updated = newProperties[key].FirstOrDefault();
            if (item.Kind == RecordPreviewKind.Image && key == "Priority"
                && (before is null || after is null) && (updated ?? old)!.Value == "0") continue;
            if (old?.Value == updated?.Value && old?.DisplayValue == updated?.DisplayValue) continue;
            Add((updated ?? old)!.Label, old?.DisplayValue, updated?.DisplayValue);
        }

        Compact = modified && item.Kind == RecordPreviewKind.Text && Fields.Count == 0
            && Short(RecordPresentation.Display(before!)) && Short(RecordPresentation.Display(after!));
        PlaceCount = Math.Max(1, count);

        static bool Short(string value) => value.Length is > 0 and <= 80 && !value.Contains('\n') && !value.Contains('\r');
        RecordHighlights? Highlight(string? old, string? updated) => !modified || old == updated ? null
            : RecordHighlights.Index(RecordTextDiff.Build(old, updated), ref count);
        void Add(string label, string? old, string? updated, bool isLink = false)
        {
            if (string.IsNullOrEmpty(old) && string.IsNullOrEmpty(updated)) return;
            Fields.Add(new(label, old, updated, Highlight(old, updated), isLink));
        }
    }
}
