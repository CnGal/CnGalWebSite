using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.Application.Examines;

internal sealed class SectionQuery
{
    private readonly Dictionary<Operation, Examine> own = [];
    private readonly HashSet<Operation> locked = [];
    public bool Duplicate { get; private set; }
    public IEnumerable<Examine> Own => own.Values;
    public IEnumerable<Examine> Editable => own.Values.Where(e => !locked.Contains(e.Operation));
    public Examine Pending(Operation op) => own.GetValueOrDefault(op);
    public EditState this[Operation op] => locked.Contains(op) ? EditState.Locked :
        own.ContainsKey(op) ? EditState.Preview : EditState.Normal;

    public static IQueryable<Examine> For(IQueryable<Examine> records, long id, Operation operation)
        => operation switch
        {
            Operation.EstablishMain or Operation.EstablishMainPage or Operation.EstablishAddInfor or
            Operation.EstablishImages or Operation.EstablishRelevances or Operation.EstablishTags or
            Operation.EstablishAudio or Operation.EstablishWebsite => records.Where(e => e.EntryId == id),
            Operation.EditArticleMain or Operation.EditArticleMainPage or Operation.EditArticleRelevanes =>
                records.Where(e => e.ArticleId == id),
            Operation.EditVideoMain or Operation.EditVideoMainPage or Operation.EditVideoImages or Operation.EditVideoRelevanes =>
                records.Where(e => e.VideoId == id),
            Operation.EditTagMain or Operation.EditTagChildTags or Operation.EditTagChildEntries =>
                records.Where(e => e.TagId == id),
            Operation.EditPeripheryMain or Operation.EditPeripheryImages or Operation.EditPeripheryRelatedEntries or
            Operation.EditPeripheryRelatedPeripheries => records.Where(e => e.PeripheryId == id),
            Operation.EditFavoriteFolderMain => records.Where(e => e.FavoriteFolderId == id),
            Operation.EditPlayedGameMain => records.Where(e => e.PlayedGameId == id),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

    public static IQueryable<Examine> Headers(IQueryable<Examine> records) => records.Select(e => new Examine
    {
        Id = e.Id, ApplicationUserId = e.ApplicationUserId, Operation = e.Operation, IsPassed = e.IsPassed,
        PrepositionExamineId = e.PrepositionExamineId, EntryId = e.EntryId, ArticleId = e.ArticleId,
        VideoId = e.VideoId, TagId = e.TagId, PeripheryId = e.PeripheryId, FavoriteFolderId = e.FavoriteFolderId,
        PlayedGameId = e.PlayedGameId, DisambigId = e.DisambigId, CommentId = e.CommentId
    });

    public static bool SingleTarget(Examine e) =>
        new long?[] { e.EntryId, e.ArticleId, e.VideoId, e.TagId, e.PeripheryId, e.FavoriteFolderId,
            e.PlayedGameId, e.DisambigId, e.CommentId }.Count(x => x.HasValue) == 1;

    public static Task<bool> LockedAsync(IQueryable<Examine> records, long id, string userId, Operation op) =>
        For(records, id, op).AnyAsync(e => e.Operation == op && e.IsPassed == null && e.ApplicationUserId != userId);

    public static async Task<SectionQuery> ReadAsync(IQueryable<Examine> records, EditLayout layout,
        long id, string userId, bool statesOnly = false)
    {
        var result = new SectionQuery();
        var operations = layout.Sections.Select(s => s.Operation).ToArray();
        var pending = For(records.AsNoTracking(), id, layout.Main)
            .Where(e => e.IsPassed == null && operations.Contains(e.Operation));
        result.locked.UnionWith(await pending.Where(e => e.ApplicationUserId != userId)
            .Select(e => e.Operation).Distinct().ToListAsync());
        if (userId == null) return result;

        var mine = pending.Where(e => e.ApplicationUserId == userId)
            .OrderByDescending(e => e.ApplyTime).ThenByDescending(e => e.Id);
        var rows = statesOnly
            ? await Headers(mine).ToListAsync()
            : await mine.ToListAsync();
        foreach (var record in rows)
            if (!result.own.TryAdd(record.Operation, record))
            {
                result.Duplicate = true;
                System.Diagnostics.Trace.TraceWarning("同一分区存在多条待审记录，忽略 #{0}", record.Id);
            }
        return result;
    }
}
