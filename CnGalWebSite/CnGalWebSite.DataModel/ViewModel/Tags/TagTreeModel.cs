using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace CnGalWebSite.DataModel.ViewModel.Tags
{
    public class TagTreeModel
    {
        public string Icon { get; set; }

        public string Title { get; set; }

        public long Id { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? ParentId { get; set; }

        public int EntryCount { get; set; }

        public List<TagTreeModel> Children { get; set; } = new List<TagTreeModel>();

        /// <summary>将扁平响应组装为树。旧服务端忽略 flat 参数时保留原有嵌套结构。</summary>
        public static List<TagTreeModel> FromFlat(List<TagTreeModel> nodes)
        {
            if (nodes.All(node => node.ParentId == null)) return nodes;
            var byId = nodes.ToDictionary(node => node.Id);
            var roots = new List<TagTreeModel>();
            foreach (var node in nodes)
            {
                if (node.ParentId is not long parentId)
                    roots.Add(node);
                else if (byId.TryGetValue(parentId, out var parent))
                {
                    parent.Children.Add(node);
                    node.ParentId = null;
                }
            }
            return roots;
        }
    }
}
