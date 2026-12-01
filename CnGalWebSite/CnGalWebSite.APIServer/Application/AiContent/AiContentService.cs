using System.Collections.Frozen;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Search;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.Application.AiContent;

public sealed class AiContentService(AppDbContext dbContext, AiContentCache cache) : IAiContentService
{
    public async Task<IReadOnlySet<int>> GetEffectiveTagIdsAsync(CancellationToken cancellationToken = default)
        => (await GetSnapshotAsync(cancellationToken)).TagIds;

    public async Task<IReadOnlySet<int>> GetAiGameIdsAsync(CancellationToken cancellationToken = default)
        => (await GetSnapshotAsync(cancellationToken)).GameIds;

    public async Task<IQueryable<int>> QueryAiGameIdsAsync(CancellationToken cancellationToken = default)
        => QueryAiGameIds((await GetEffectiveTagIdsAsync(cancellationToken)).ToArray());

    private Task<AiContentCache.Snapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        => dbContext.Database.CurrentTransaction is null
            ? cache.GetAsync(LoadSnapshotAsync, cancellationToken)
            : LoadSnapshotAsync(cancellationToken);

    private async Task<AiContentCache.Snapshot> LoadSnapshotAsync(CancellationToken cancellationToken)
    {
        var roots = await dbContext.AiTagRules.AsNoTracking().Select(x => x.TagId).ToListAsync(cancellationToken);
        if (roots.Count == 0) return new(FrozenSet<int>.Empty, FrozenSet<int>.Empty);

        var nodes = await dbContext.Tags.AsNoTracking()
            .Select(x => new { x.Id, ParentId = EF.Property<int?>(x, "ParentCodeNavigationId") })
            .ToListAsync(cancellationToken);
        var tagIds = ResolveDescendants(roots, nodes.Select(x => (x.Id, x.ParentId)));
        var gameIds = await QueryAiGameIds(tagIds.ToArray()).ToListAsync(cancellationToken);
        return new(tagIds.ToFrozenSet(), gameIds.ToFrozenSet());
    }

    private IQueryable<int> QueryAiGameIds(int[] tagIds)
    {
        var entries = dbContext.Entries.AsNoTracking();
        var aiGames = tagIds.Length == 0
            ? entries.Where(entry => false)
            : entries.Where(entry => entry.Type == EntryType.Game && entry.Tags.Any(tag => tagIds.Contains(tag.Id)));
        return aiGames.Select(entry => entry.Id);
    }

    public async Task<Dictionary<int, bool>> ClassifyGamesAsync(IEnumerable<int> gameIds, CancellationToken cancellationToken = default)
    {
        var ids = gameIds.Distinct().ToArray();
        if (ids.Length == 0) return [];

        var aiIds = await GetAiGameIdsAsync(cancellationToken);
        return ids.ToDictionary(id => id, aiIds.Contains);
    }

    public IQueryable<Entry> ApplyGameFilter(IQueryable<Entry> query, AiContentMode mode, IQueryable<int> aiGameIds)
        => mode switch
        {
            AiContentMode.Hide => query.Where(x => !aiGameIds.Contains(x.Id)),
            AiContentMode.Only => query.Where(x => aiGameIds.Contains(x.Id)),
            _ => query,
        };

    public async Task<int> GetDescendantCountAsync(int tagId, CancellationToken cancellationToken = default)
        => Math.Max(0, (await GetDescendantTagIdsAsync(tagId, cancellationToken)).Count - 1);

    public async Task<Dictionary<int, int>> GetDescendantCountsAsync(
        IEnumerable<int> tagIds,
        CancellationToken cancellationToken = default)
    {
        var ids = tagIds.Distinct().ToArray();
        if (ids.Length == 0) return [];

        var nodes = await dbContext.Tags.AsNoTracking()
            .Select(x => new { x.Id, ParentId = EF.Property<int?>(x, "ParentCodeNavigationId") })
            .ToListAsync(cancellationToken);
        var hierarchy = nodes.Select(x => (x.Id, x.ParentId)).ToArray();
        return ids.ToDictionary(
            id => id,
            id => Math.Max(0, ResolveDescendants([id], hierarchy).Count - 1));
    }

    public async Task<HashSet<int>> GetDescendantTagIdsAsync(int tagId, CancellationToken cancellationToken = default)
    {
        var nodes = await dbContext.Tags.AsNoTracking()
            .Select(x => new { x.Id, ParentId = EF.Property<int?>(x, "ParentCodeNavigationId") })
            .ToListAsync(cancellationToken);
        return ResolveDescendants([tagId], nodes.Select(x => (x.Id, x.ParentId)));
    }

    public async Task<List<EntryInforTipViewModel>> ApplyToEntryCardsAsync(
        IEnumerable<EntryInforTipViewModel> entries,
        AiContentMode mode,
        CancellationToken cancellationToken = default)
    {
        var items = entries.ToList();
        if (mode == AiContentMode.None) return items;

        var gameIds = items.Where(item => item.Type == EntryType.Game).Select(item => item.Id);
        var classifications = await ClassifyGamesAsync(gameIds, cancellationToken);
        items = items
            .Where(item => item.Type != EntryType.Game || mode switch
            {
                AiContentMode.Hide => !classifications.GetValueOrDefault(item.Id),
                AiContentMode.Only => classifications.GetValueOrDefault(item.Id),
                _ => true,
            })
            .ToList();

        if (mode == AiContentMode.Mask)
        {
            foreach (var item in items.Where(item => item.Type == EntryType.Game))
                item.IsAiGenerated = classifications.GetValueOrDefault(item.Id);
        }

        return items;
    }

    internal static HashSet<int> ResolveDescendants(IEnumerable<int> roots, IEnumerable<(int Id, int? ParentId)> nodes)
    {
        var children = nodes
            .Where(x => x.ParentId.HasValue)
            .GroupBy(x => x.ParentId!.Value)
            .ToDictionary(x => x.Key, x => x.Select(y => y.Id).ToArray());
        var result = new HashSet<int>();
        var pending = new Stack<int>(roots.Distinct());
        while (pending.TryPop(out var id))
        {
            if (!result.Add(id)) continue;
            if (children.TryGetValue(id, out var childIds))
                foreach (var childId in childIds) pending.Push(childId);
        }
        return result;
    }
}
