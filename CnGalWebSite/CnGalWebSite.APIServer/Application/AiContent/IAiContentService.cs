using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Search;

namespace CnGalWebSite.APIServer.Application.AiContent;

public interface IAiContentService
{
    Task<IReadOnlySet<int>> GetEffectiveTagIdsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlySet<int>> GetAiGameIdsAsync(CancellationToken cancellationToken = default);
    Task<IQueryable<int>> QueryAiGameIdsAsync(CancellationToken cancellationToken = default);
    Task<Dictionary<int, bool>> ClassifyGamesAsync(IEnumerable<int> gameIds, CancellationToken cancellationToken = default);
    IQueryable<Entry> ApplyGameFilter(IQueryable<Entry> query, AiContentMode mode, IQueryable<int> aiGameIds);
    Task<int> GetDescendantCountAsync(int tagId, CancellationToken cancellationToken = default);
    Task<Dictionary<int, int>> GetDescendantCountsAsync(IEnumerable<int> tagIds, CancellationToken cancellationToken = default);
    Task<HashSet<int>> GetDescendantTagIdsAsync(int tagId, CancellationToken cancellationToken = default);
    Task<List<EntryInforTipViewModel>> ApplyToEntryCardsAsync(IEnumerable<EntryInforTipViewModel> entries, AiContentMode mode, CancellationToken cancellationToken = default);
}
