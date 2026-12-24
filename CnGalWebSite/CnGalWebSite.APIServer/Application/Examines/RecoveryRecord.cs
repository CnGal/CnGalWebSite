using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.ExamineModel.Entries;
using CnGalWebSite.DataModel.ExamineModel.Shared;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CnGalWebSite.APIServer.Application.Examines;

/// <summary>回放前核验差异结构和关联目标。旧版主要信息快照仅在内存中转换为可编辑字段。</summary>
internal static class RecoveryRecord
{
    public static async Task<Examine> ReadAsync(AppDbContext db, EditSection part, Examine record)
    {
        if (!Enum.IsDefined(record.Version)) throw new InvalidDataException();
        var op = record.Operation;
        // 正文直接保存 Markdown 原文，清空正文时可以是 null。其余操作必须有结构化差异。
        if (op is Operation.EstablishMainPage or Operation.EditArticleMainPage or Operation.EditVideoMainPage)
            return record;

        if (record.Context == null) throw new InvalidDataException();
        var json = JObject.Parse(record.Context);
        JToken Field(string name) => json.GetValue(name, StringComparison.OrdinalIgnoreCase);
        var entries = new HashSet<int>();
        var tags = new HashSet<int>();
        var articles = new HashSet<long>();
        var videos = new HashSet<long>();
        var peripheries = new HashSet<long>();
        JArray Rows(string name) => Field(name) as JArray ?? [];
        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException();
        }
        switch (op)
        {
            case Operation.EstablishMain:
            case Operation.EditArticleMain:
            case Operation.EditVideoMain:
            case Operation.EditTagMain:
            case Operation.EditPeripheryMain:
                var main = json.ToObject<ExamineMain>();
                if (Field("Items") == null && record.Version == ExamineVersion.V1_0 && Field("Name") != null)
                {
                    var fields = json.Properties().Where(p => p.Name == "ParentTagId" ||
                        part.ModelType.GetProperty(p.Name) != null && p.Name is not ("Id" or "Note"));
                    main.Items = fields.Select(p => new ExamineMainAlone { Key = p.Name,
                        Value = p.Value.Type == JTokenType.Null ? null : p.Value.Value<string>() }).ToList();
                    record = new Examine { Operation = op, Context = JsonConvert.SerializeObject(main), Version = record.Version };
                }
                Require(main.Items is { Count: > 0 } && main.Items.All(i => i.Key is not (null or "Id" or "Note") &&
                    (part.ModelType.GetProperty(i.Key) != null || op == Operation.EditTagMain && i.Key == "ParentTagId")));
                if (main.Items.FirstOrDefault(i => i.Key == "ParentTagId")?.Value is { Length: > 0 } parent && parent != "0")
                    tags.Add(int.Parse(parent));
                break;
            case Operation.EstablishAddInfor:
                var info = json.ToObject<EntryAddInfor>();
                Require(info.Information.Count + info.Staffs.Count + info.Releases.Count +
                    (info.Booking?.Goals?.Count ?? 0) + (info.Booking?.MainInfor?.Count ?? 0) > 0);
                entries.UnionWith(info.Staffs.Where(i => !i.IsDelete && i.StaffId.HasValue).Select(i => i.StaffId.Value));
                break;
            case Operation.EstablishTags:
            case Operation.EditTagChildTags:
            case Operation.EditTagChildEntries:
            case Operation.EditPeripheryRelatedEntries:
            case Operation.EditPeripheryRelatedPeripheries:
                var rows = Rows(op switch
                {
                    Operation.EstablishTags => "Tags",
                    Operation.EditTagChildTags => "ChildTags",
                    Operation.EditTagChildEntries => "ChildEntries",
                    _ => "Relevances"
                });
                Require(rows.Count > 0);
                foreach (var row in rows.Cast<JObject>())
                {
                    var key = op switch
                    {
                        Operation.EditTagChildEntries or Operation.EditPeripheryRelatedEntries => "EntryId",
                        Operation.EditPeripheryRelatedPeripheries => "PeripheryId",
                        _ => "TagId"
                    };
                    var id = row.GetValue(key, StringComparison.OrdinalIgnoreCase)?.Value<long>() ?? 0;
                    Require(id > 0);
                    if (row.GetValue("IsDelete", StringComparison.OrdinalIgnoreCase)?.Value<bool>() == true) continue;
                    if (key == "EntryId") entries.Add(checked((int)id));
                    else if (key == "TagId") tags.Add(checked((int)id));
                    else peripheries.Add(id);
                }
                break;
            case Operation.EstablishRelevances:
            case Operation.EditArticleRelevanes:
            case Operation.EditVideoRelevanes:
                var links = json.ToObject<EntryRelevances>().Relevances;
                Require(links.Count > 0);
                foreach (var link in links.Where(l => !l.IsDelete))
                {
                    switch (link.Type)
                    {
                        case RelevancesType.Entry: entries.Add(int.Parse(link.DisplayName)); break;
                        case RelevancesType.Article: articles.Add(long.Parse(link.DisplayName)); break;
                        case RelevancesType.Video: videos.Add(long.Parse(link.DisplayName)); break;
                        case RelevancesType.Outlink: Require(!string.IsNullOrWhiteSpace(link.Link)); break;
                        default: throw new InvalidDataException();
                    }
                }
                break;
            case Operation.EstablishWebsite:
                Require(Rows("Images").Count + Rows("MainInfor").Count > 0);
                break;
            default:
                var media = Rows(op == Operation.EstablishAudio ? "Audio" : "Images");
                Require(media.Count > 0 && media.Cast<JObject>().All(m =>
                    !string.IsNullOrWhiteSpace(m.GetValue("Url", StringComparison.OrdinalIgnoreCase)?.Value<string>())));
                break;
        }

        if (entries.Count > 0) Require(await db.Entries.CountAsync(e => entries.Contains(e.Id) && !e.IsHidden) == entries.Count);
        if (tags.Count > 0) Require(await db.Tags.CountAsync(e => tags.Contains(e.Id) && !e.IsHidden) == tags.Count);
        if (articles.Count > 0) Require(await db.Articles.CountAsync(e => articles.Contains(e.Id) && !e.IsHidden) == articles.Count);
        if (videos.Count > 0) Require(await db.Videos.CountAsync(e => videos.Contains(e.Id) && !e.IsHidden) == videos.Count);
        if (peripheries.Count > 0) Require(await db.Peripheries.CountAsync(e => peripheries.Contains(e.Id) && !e.IsHidden) == peripheries.Count);
        return record;
    }
}
