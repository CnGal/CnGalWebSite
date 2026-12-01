namespace CnGalWebSite.DataModel.Helper;

/// <summary>忽略换行编码和编辑器补齐的文末换行，保留 Markdown 中有意义的空格、缩进及内部空行。</summary>
public static class MarkdownContentComparer
{
    public static bool AreEquivalent(string left, string right) => Normalize(left) == Normalize(right);

    private static string Normalize(string value) =>
        (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
}
