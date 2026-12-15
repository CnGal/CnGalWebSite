namespace CnGalWebSite.SDK.MainSite.Models;

public enum RecordChangeKind { Unchanged, Added, Removed, Modified, Unknown, Submission }

public sealed record RecordDiffItem(RecordPreviewItem? Before, RecordPreviewItem? After,
    RecordChangeKind Change, bool BeforeKnown = true)
{
    public RecordPreviewItem Item => After ?? Before!;
    public bool Changed => Change != RecordChangeKind.Unchanged;
}

public sealed record RecordDiff(IReadOnlyList<RecordDiffItem> Items)
{
    public bool HasChanges => Items.Any(i => i.Changed);
}

public static class RecordDiffBuilder
{
    public static RecordDiff Build(RecordPreviewModel? before, RecordPreviewModel? after, bool submissionOnly = false)
    {
        var left = before?.Items ?? [];
        var right = after?.Items ?? [];
        if (submissionOnly)
            return new(right.Where(Meaningful).Select(i => new RecordDiffItem(null, i, RecordChangeKind.Submission, false)).ToList());

        // Match by occurrence, not object reference. Keep the original order even for repeated keys.
        var pairs = new int?[left.Count];
        var taken = new bool[right.Count];
        var oldIndex = Index(left);
        var newIndex = Index(right);
        foreach (var bucket in oldIndex)
        {
            if (!newIndex.TryGetValue(bucket.Key, out var candidates)) continue;
            foreach (var i in bucket.Value)
            {
                var match = candidates.FindIndex(j => Equal(left[i], right[j]));
                if (match < 0) continue;
                Pair(i, candidates[match]);
                candidates.RemoveAt(match);
            }
        }

        // A media URL may survive a rename or a reorder (audio keys contain the list index).
        MatchUnique(RecordPreviewKind.Audio, item => item.Url ?? item.Value);
        if (before?.IsComplete == true && after?.IsComplete == true)
        {
            MatchUnique(RecordPreviewKind.Image, item => item.Url ?? item.Value);
            // Compare the actual file before trusting captions or sort positions, which can move.
            MatchUnique(RecordPreviewKind.Image, item => ImageAddress(item, original: false));
            MatchUnique(RecordPreviewKind.Image, item => ImageAddress(item, original: true));
            MatchUnique(RecordPreviewKind.Image, item => Normalize(item.Label).Trim());
            MatchUnique(RecordPreviewKind.Image, item =>
                int.TryParse(item.Properties.FirstOrDefault(p => p.Key == "Priority")?.Value, out var priority)
                    && priority != 0 ? priority.ToString() : null);
        }

        foreach (var bucket in oldIndex)
        {
            if (bucket.Key.Kind == RecordPreviewKind.Image || !newIndex.TryGetValue(bucket.Key, out var candidates)) continue;
            if (bucket.Key.Kind == RecordPreviewKind.Text)
            {
                foreach (var (old, updated) in bucket.Value.Where(i => pairs[i] is null).Zip(candidates))
                    Pair(old, updated);
                continue;
            }
            if (bucket.Value.Where(i => pairs[i] is null).Take(2).ToArray() is [var i]
                && candidates.Where(j => !taken[j]).Take(2).ToArray() is [var j])
                Pair(i, j);
        }

        var result = new List<RecordDiffItem>(left.Count + right.Count);
        for (var i = 0; i < left.Count; i++)
        {
            var old = left[i];
            if (pairs[i] is int j)
            {
                var change = !old.IsKnown || !right[j].IsKnown ? RecordChangeKind.Unknown
                    : Equal(old, right[j]) ? RecordChangeKind.Unchanged : RecordChangeKind.Modified;
                result.Add(new(old, right[j], change, old.IsKnown));
            }
            else if (Meaningful(old))
                result.Add(new(old, null, after?.IsComplete == true && old.IsKnown
                    ? RecordChangeKind.Removed : RecordChangeKind.Unknown, old.IsKnown));
        }
        for (var j = 0; j < right.Count; j++)
            if (!taken[j] && Meaningful(right[j]))
                result.Add(new(null, right[j], before?.IsComplete == true && right[j].IsKnown
                    ? RecordChangeKind.Added : RecordChangeKind.Unknown, before?.IsComplete == true));
        return new(result);

        void Pair(int i, int j)
        {
            pairs[i] = j;
            taken[j] = true;
        }

        void MatchUnique(RecordPreviewKind kind, Func<RecordPreviewItem, string?> identity)
        {
            var old = Unique(left, i => pairs[i] is null);
            var updated = Unique(right, j => !taken[j]);
            foreach (var (key, i) in old)
                if (i >= 0 && updated.TryGetValue(key, out var j) && j >= 0)
                    Pair(i, j);

            Dictionary<(string, string), int> Unique(List<RecordPreviewItem> items, Func<int, bool> available)
            {
                var index = new Dictionary<(string, string), int>();
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item.Kind != kind || !available(i) || !item.IsKnown) continue;
                    var value = identity(item);
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    var key = (item.Group, value);
                    if (!index.TryAdd(key, i)) index[key] = -1;
                }
                return index;
            }
        }
    }

    private static Dictionary<(RecordPreviewKind Kind, string Group, string Key), List<int>> Index(List<RecordPreviewItem> items)
        => Enumerable.Range(0, items.Count)
            .GroupBy(i => (items[i].Kind, items[i].Group, items[i].RepeatedFieldKey ?? items[i].Key))
            .ToDictionary(group => group.Key, group => group.ToList());

    // Matching keys only. Never replace the displayed URL or discard a change to its query.
    private static string? ImageAddress(RecordPreviewItem item, bool original)
    {
        if (!Uri.TryCreate(item.Url ?? item.Value, UriKind.Absolute, out var url)
            || url.Scheme is not ("http" or "https")) return null;

        // The drawing bed stores the COS fallback URL after the first '?' of a gallery URL.
        if (url.Host == "tucang.cngal.top" && url.AbsolutePath.StartsWith("/api/image/show/", StringComparison.Ordinal))
        {
            if (!original) return url.Authority + url.AbsolutePath;
            if (url.Query.Length <= 1 || !Uri.TryCreate(Uri.UnescapeDataString(url.Query[1..]), UriKind.Absolute, out var fallback)
                || fallback.Scheme is not ("http" or "https")) return null;
            url = fallback;
        }

        var path = url.AbsolutePath;
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".avif" or ".svg")) return null;
        var stem = path[..^extension.Length];
        if (stem.EndsWith(".md", StringComparison.Ordinal) || stem.EndsWith(".th", StringComparison.Ordinal))
            stem = stem[..^3];

        var file = Path.GetFileName(stem);
        if (original && file.Length is 32 or 40 or 64 && file.All(char.IsAsciiHexDigit))
            return "hash/" + file.ToLowerInvariant();
        var host = url.Host == "pic.cngal.top" ? "image.cngal.org" : url.Authority;
        return host + stem + extension;
    }

    private static bool Equal(RecordPreviewItem left, RecordPreviewItem right) => left.Kind == right.Kind
        && Normalize(left.Group) == Normalize(right.Group)
        && Normalize(left.Label) == Normalize(right.Label)
        && Normalize(left.Value) == Normalize(right.Value)
        && Normalize(left.DisplayValue) == Normalize(right.DisplayValue)
        && Normalize(left.Url) == Normalize(right.Url)
        && Normalize(left.Html) == Normalize(right.Html)
        && PropertiesEqual(left.Properties, right.Properties);

    private static bool PropertiesEqual(
        IEnumerable<RecordPreviewProperty> left, IEnumerable<RecordPreviewProperty> right) =>
        left.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => (p.Key, p.Label, Normalize(p.Value), Normalize(p.DisplayValue)))
            .SequenceEqual(right.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => (p.Key, p.Label, Normalize(p.Value), Normalize(p.DisplayValue))));

    private static bool Meaningful(RecordPreviewItem item) => !string.IsNullOrEmpty(item.Value)
        || item.Properties.Any(p => !string.IsNullOrEmpty(p.Value));

    private static string Normalize(string? value) => (value ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
}
