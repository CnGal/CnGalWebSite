using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.ExamineModel.Shared;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace CnGalWebSite.APIServer.Application.Examines;

/// <summary>游戏主审核 → 新角色主审核 → 角色各分区。已有角色的编辑不参与跨词条依赖。</summary>
internal static class GameRoleReviews
{
    public static string Field(Examine main, string key)
    {
        if (main?.Operation != Operation.EstablishMain || string.IsNullOrEmpty(main.Context)) return null;
        try { return JsonConvert.DeserializeObject<ExamineMain>(main.Context)?.Items?.FirstOrDefault(i => i?.Key == key)?.Value; }
        catch (JsonException) { return null; }
    }

    public static bool IsCreation(Examine main, EntryType type) =>
        main?.EntryId > 0 && SectionQuery.SingleTarget(main) &&
        Enum.TryParse<EntryType>(Field(main, nameof(Entry.Type)), out var parsed) && parsed == type &&
        !string.IsNullOrWhiteSpace(Field(main, nameof(Entry.Name)));

    public static bool IsChild(Examine game, Examine role) =>
        IsCreation(game, EntryType.Game) && game.PrepositionExamineId == null &&
        IsCreation(role, EntryType.Role) && game.EntryId != role.EntryId &&
        role.PrepositionExamineId == game.Id && game.ApplicationUserId == role.ApplicationUserId;

    public static async Task<bool> ValidParentAsync(AppDbContext db, Examine header, bool requirePassed)
    {
        if (header?.PrepositionExamineId is not long parentId) return true;
        var game = await db.Examines.AsNoTracking().SingleOrDefaultAsync(x => x.Id == parentId);
        if (game == null || requirePassed && game.IsPassed != true) return false;
        var main = header.Context == null ? await db.Examines.AsNoTracking().SingleAsync(x => x.Id == header.Id) : header;
        return IsChild(game, main);
    }

    public static async Task<bool> CanProcessAsync(AppDbContext db, Examine record)
    {
        if (record.PrepositionExamineId is not long parentId || parentId <= 0) return true;
        if (record.Operation == Operation.EstablishMain) return await ValidParentAsync(db, record, true);
        var parent = await db.Examines.AsNoTracking().SingleOrDefaultAsync(e => e.Id == parentId);
        if (record.EntryId == null) return parent?.IsPassed != null || parent == null;
        return parent?.IsPassed == true && parent.EntryId == record.EntryId &&
            parent.ApplicationUserId == record.ApplicationUserId && parent.Operation == Operation.EstablishMain &&
            await ValidParentAsync(db, parent, true);
    }

    public static async Task<List<Examine>> PendingChildrenAsync(AppDbContext db, Examine root)
    {
        var children = await db.Examines.Where(e => e.PrepositionExamineId == root.Id && e.IsPassed == null).ToListAsync();
        if (root.EntryId == null) return children;
        var roles = children.Where(e => IsChild(root, e)).Select(e => e.Id).ToList();
        children.RemoveAll(e => e.ApplicationUserId != root.ApplicationUserId || !SectionQuery.SingleTarget(e) ||
            (e.EntryId != root.EntryId && !roles.Contains(e.Id)));
        if (roles.Count == 0) return children;
        var parts = await db.Examines.Where(e => e.IsPassed == null && e.ApplicationUserId == root.ApplicationUserId &&
            e.PrepositionExamineId.HasValue && roles.Contains(e.PrepositionExamineId.Value)).ToListAsync();
        var roleIds = children.Where(e => roles.Contains(e.Id)).ToDictionary(e => e.Id, e => e.EntryId);
        children.AddRange(parts.Where(e => SectionQuery.SingleTarget(e) && roleIds[e.PrepositionExamineId.Value] == e.EntryId &&
            e.Operation != Operation.EstablishMain && EditLayout.Entry.Sections.Any(s => s.Operation == e.Operation)));
        return children;
    }

    public static async Task<long?> ParentGameEntryIdAsync(AppDbContext db, long entryId)
    {
        var parentId = await db.Examines.AsNoTracking()
            .Where(e => e.EntryId == entryId && e.Operation == Operation.EstablishMain && e.PrepositionExamineId != null)
            .OrderByDescending(e => e.Id)
            .Select(e => e.PrepositionExamineId)
            .FirstOrDefaultAsync();
        if (parentId is not long id) return null;
        return await db.Examines.AsNoTracking()
            .Where(e => e.Id == id && e.EntryId != null && e.EntryId != entryId)
            .Select(e => (long?)e.EntryId)
            .SingleOrDefaultAsync();
    }

    public static async Task<List<int>> CascadeEntryIdsAsync(AppDbContext db, long examineId, int rootEntryId)
    {
        var ids = await db.Examines.AsNoTracking()
            .Where(e => e.PrepositionExamineId == examineId && e.IsPassed == null &&
                e.Operation == Operation.EstablishMain && e.EntryId != null && e.EntryId != rootEntryId)
            .Select(e => e.EntryId!.Value)
            .ToListAsync();
        ids.Add(rootEntryId);
        return ids.Distinct().Order().ToList();
    }
}
