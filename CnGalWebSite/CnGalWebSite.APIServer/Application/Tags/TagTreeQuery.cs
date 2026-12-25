using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Tags;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.Application.Tags;

internal static class TagTreeQuery
{
    public static async Task<List<TagTreeModel>> ReadAsync(IQueryable<Tag> tags, int maxDepth = int.MaxValue) =>
        TagTreeModel.FromFlat(await ReadNodesAsync(tags, maxDepth));

    public static async Task<List<TagTreeModel>> ReadNodesAsync(IQueryable<Tag> tags, int maxDepth = int.MaxValue)
    {
        var rows = await tags.AsNoTracking()
            .Where(t => !t.IsHidden && !string.IsNullOrWhiteSpace(t.Name))
            .Select(t => new TagTreeModel
            {
                Id = t.Id,
                Title = t.Name,
                ParentId = EF.Property<int?>(t, "ParentCodeNavigationId")
            })
            .ToListAsync();
        var children = rows.ToLookup(t => t.ParentId);
        // 只从真正的根节点逐层展开。隐藏父节点的子树和环都不会成为可选标签。
        var nodes = children[null].ToList();
        var start = 0;
        for (var depth = 1; start < nodes.Count && depth < maxDepth; depth++)
        {
            var end = nodes.Count;
            for (var i = start; i < end; i++)
                nodes.AddRange(children[nodes[i].Id]);
            start = end;
        }
        foreach (var node in nodes)
        {
            node.Icon = node.ParentId != null
                ? children.Contains(node.Id) ? "mdi-tag-multiple" : "mdi-tag-outline"
                : node.Id switch
                {
                    1 => "mdi-gamepad-square",
                    2 => "mdi-account",
                    3 => "mdi-star",
                    4 => "mdi-group",
                    _ => "mdi-tag-multiple-outline"
                };
        }
        return nodes;
    }
}
