using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Examine;

internal sealed record RecordRawPreview(RecordHighlights Highlights, int Count)
{
    // Plain text only. Razor escapes each token, including any HTML in JSON string values.
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public IReadOnlyList<(string? Kind, string Text)>? Tokens { get; private init; }

    public static RecordRawPreview Build(string? before, string? after, string? legacy = null)
    {
        var count = 0;
        var highlights = RecordHighlights.Index(after is null ? RecordRawDiff.Parse(legacy)
            : before is null ? [new(after, RecordTextChangeKind.Unchanged)]
            : RecordTextDiff.Build(before, after, normalizeLineEndings: false), ref count);
        return new(highlights, count);
    }

    public static RecordRawPreview? Format(string? before, string? after)
    {
        if (after is null || after.AsSpan().TrimStart() is not (['{', ..] or ['[', ..])) return null;
        try
        {
            var formatted = Pretty(after);
            if (!string.IsNullOrEmpty(before))
            {
                var baseline = Pretty(before);
                // Do not hide a whitespace-only edit behind equivalent formatted snapshots.
                if (baseline == formatted && before != after) return null;
                return Build(baseline, formatted);
            }
            var preview = Build(before, formatted);
            return before is null ? preview with { Tokens = Colorize(formatted) } : preview;
        }
        catch (JsonException) { return null; }
    }

    private static string Pretty(string source)
    {
        using var document = JsonDocument.Parse(source);
        return JsonSerializer.Serialize(document.RootElement, Indented);
    }

    private static List<(string?, string)> Colorize(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        var parts = new List<(string?, string)>();
        var last = 0;
        while (reader.Read())
        {
            var kind = reader.TokenType switch
            {
                JsonTokenType.PropertyName => "key",
                JsonTokenType.String => "string",
                JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False or JsonTokenType.Null => "literal",
                _ => null
            };
            if (kind is null) continue;
            var start = (int)reader.TokenStartIndex;
            var length = reader.ValueSpan.Length + (kind == "literal" ? 0 : 2);
            if (start > last) parts.Add((null, Encoding.UTF8.GetString(bytes, last, start - last)));
            parts.Add((kind, Encoding.UTF8.GetString(bytes, start, length)));
            last = start + length;
        }
        if (last < bytes.Length) parts.Add((null, Encoding.UTF8.GetString(bytes, last, bytes.Length - last)));
        return parts;
    }
}
