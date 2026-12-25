using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Tags;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.Application.Tags;

internal static class TagTreeQuery
{
    public static async Task<List<TagTreeModel>> ReadAsync(IQueryable<Tag> tags)
    {
        var rows = await tags.AsNoTracking()
            .Where(t => !t.IsHidden && !string.IsNullOrWhiteSpace(t.Name))
            .Select(t => new { t.Id, t.Name, ParentId = EF.Property<int?>(t, "ParentCodeNavigationId") })
            .ToListAsync();
        var nodes = rows.ToDictionary(t => t.Id, t => new TagTreeModel { Id = t.Id, Title = t.Name });
        var roots = new List<TagTreeModel>();
        // 只从真正的根节点返回树。隐藏父节点的子树和环都不会成为可选标签。
        foreach (var row in rows)
        {
            var node = nodes[row.Id];
            if (row.ParentId is int parentId)
            {
                if (nodes.TryGetValue(parentId, out var parent))
                    parent.Children.Add(node);
                continue;
            }
            node.Icon = row.Id switch
            {
                1 => "mdi-gamepad-square",
                2 => "mdi-account",
                3 => "mdi-star",
                4 => "mdi-group",
                _ => "mdi-tag-multiple-outline"
            };
            roots.Add(node);
        }
        foreach (var node in nodes.Values)
            node.Icon ??= node.Children.Count > 0 ? "mdi-tag-multiple" : "mdi-tag-outline";
        return roots;
    }
}
