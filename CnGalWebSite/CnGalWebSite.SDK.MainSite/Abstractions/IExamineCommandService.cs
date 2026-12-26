using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.SDK.MainSite.Models;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface IExamineCommandService
{
    Task<SdkResult<bool>> SubmitHomeBannerAsync(HomeBannerEditModel draft, CancellationToken token = default);

    /// <summary>
    /// 通过或驳回审核。
    /// </summary>
    Task<SdkResult<bool>> ProcExamineAsync(long id, bool isPassed, string comments = "", CancellationToken cancellationToken = default);

    /// <summary>
    /// 撤销当前用户在指定内容上的待审核编辑。文章按整篇撤销，其他内容按编辑区块撤销。
    /// </summary>
    Task<SdkResult<bool>> RevokePendingEditAsync(ExaminedNormalListModelType type, long objectId, Operation operation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 修改审阅状态（已读/忽略）。
    /// </summary>
    Task<SdkResult<bool>> EditReviewStateAsync(long[] examineIds, EditRecordReviewState state, CancellationToken cancellationToken = default);

    /// <summary>
    /// 添加或取消关注词条。
    /// </summary>
    Task<SdkResult<bool>> EditUserMonitorsAsync(int[] ids, bool inMonitor, CancellationToken cancellationToken = default);
}
