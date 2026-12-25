using System.Collections.Generic;
using System.Linq;
using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.DataModel.ViewModel.Tags;

/// <summary>词条只能添加对应顶级标签下的子孙标签。组织对应「制作组」。</summary>
public sealed class EntryTagOptions
{
    private static readonly List<TagTreeModel> EmptyTree = [];

    public TagTreeModel Root { get; }
    public List<TagTreeModel> Tree { get; }
    public HashSet<string> Names { get; } = [];

    public EntryTagOptions(IEnumerable<TagTreeModel> roots, EntryType type)
    {
        // 顶级标签的种子 ID 与 EntryType 的枚举顺序不同。
        var rootId = type switch
        {
            EntryType.Game => 1,
            EntryType.Role => 2,
            EntryType.Staff => 3,
            EntryType.ProductionGroup => 4,
            _ => 0
        };
        Root = rootId == 0 || roots == null ? null : roots.FirstOrDefault(tag => tag.Id == rootId);
        Tree = Root?.Children ?? EmptyTree;
        CollectNames(Tree);
    }

    public string[] Unavailable(IEnumerable<string> names) =>
        names.Where(name => !string.IsNullOrWhiteSpace(name) && !Names.Contains(name)).Distinct().ToArray();

    private void CollectNames(IEnumerable<TagTreeModel> tags)
    {
        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag.Title)) continue;
            Names.Add(tag.Title);
            if (tag.Children is { Count: > 0 }) CollectNames(tag.Children);
        }
    }
}
