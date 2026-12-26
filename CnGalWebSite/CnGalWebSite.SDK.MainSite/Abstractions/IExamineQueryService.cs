using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.EditRecords;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.SDK.MainSite.Models;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

/// <summary>
/// 审核查询。调用方取消时抛出 OperationCanceledException；HTTP 超时仍返回失败结果。
/// 身份变化时最多重试一次，再次变化返回 EXAMINE_AUTH_CONTEXT_CHANGED。
/// </summary>
public interface IExamineQueryService
{
    Task<SdkResult<List<BannerGame>>> SearchBannerGamesAsync(string query, CancellationToken token = default);
    Task<SdkResult<BannerGame>> GetBannerGameAsync(int id, CancellationToken token = default);
    Task<SdkResult<PublishedBanners>> ListPublishedBannersAsync(int page, CancellationToken token = default);

    /// <summary>当前用户是否可访问审核列表。</summary>
    Task<SdkResult<bool>> GetExamineAccessAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询审核列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExamineOverviewModel, ExamineSortField>>> GetExaminesAsync(
        QueryParameterModel<ExamineSortField> parameter,
        CancellationToken cancellationToken = default, bool bannersOnly = false);

    /// <summary>
    /// 分页查询用户审阅记录列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<UserReviewEditRecordOverviewModel, UserReviewEditRecordSortField>>> GetUserReviewEditRecordsAsync(
        QueryParameterModel<UserReviewEditRecordSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询用户监控列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<UserMonitorOverviewModel, UserMonitorSortField>>> GetUserMonitorsAsync(
        QueryParameterModel<UserMonitorSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取用户内容中心概览数据。
    /// </summary>
    Task<SdkResult<UserContentCenterViewModel>> GetUserContentCenterAsync(
        CancellationToken cancellationToken = default);

    /// <summary>获取当前用户本人提交的待审核内容预览。</summary>
    Task<SdkResult<List<UserPendingDataModel>>> GetUserPendingDataAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取编辑记录概览（某条目/文章/标签/视频/周边的全部已通过审核记录）。
    /// </summary>
    Task<SdkResult<ExaminesOverviewViewModel>> GetExaminesOverviewAsync(
        long examineId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取单条审核记录详情。
    /// </summary>
    Task<SdkResult<ExamineViewModel>> GetExamineDetailAsync(
        long examineId,
        CancellationToken cancellationToken = default);

    /// <summary>绕过详情缓存重新获取审核记录，用于前置审核处理后的状态刷新。</summary>
    Task<SdkResult<ExamineViewModel>> RefreshExamineDetailAsync(
        long examineId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按对象类型调用历史重建接口，返回截至两次已通过编辑的完整内容。
    /// 两个编号必须属于同一对象，基准版本的通过顺序不得晚于目标版本。
    /// </summary>
    Task<SdkResult<EditRecordComparison>> GetEditRecordComparisonAsync(
        ExaminedNormalListModelType type,
        long contrastId,
        long currentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取一条已通过审核记录相对上一通过版本的历史对比。
    /// 审核详情接口返回的前后快照对已通过记录不包含历史状态，展示变更摘要时应使用此方法。
    /// </summary>
    Task<SdkResult<EditRecordComparison>> GetApprovedExamineComparisonAsync(
        long examineId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取词条详情卡片使用的最近编辑记录和可见总数。
    /// </summary>
    Task<SdkResult<EntryEditRecordPreview>> GetEntryEditRecordPreviewAsync(
        int entryId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取指定文章的编辑记录列表（已通过的审核记录）。
    /// </summary>
    Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetArticleEditRecordsAsync(
        long articleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取指定视频的编辑记录列表（已通过的审核记录）。
    /// </summary>
    Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetVideoEditRecordsAsync(
        long videoId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取指定标签的编辑记录列表（已通过的审核记录）。
    /// </summary>
    Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetTagEditRecordsAsync(
        long tagId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取指定周边的编辑记录列表（已通过的审核记录）。
    /// </summary>
    Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetPeripheryEditRecordsAsync(
        long peripheryId,
        CancellationToken cancellationToken = default);
}
