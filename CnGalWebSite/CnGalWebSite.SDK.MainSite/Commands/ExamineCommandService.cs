using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.EditRecords;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class ExamineCommandService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<ExamineCommandService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor)
    : CommandServiceBase(httpClient, publicCache), IExamineCommandService
{

    protected override ILogger Logger => logger;

    public async Task<SdkResult<bool>> RevokePendingEditAsync(ExaminedNormalListModelType type, long objectId, Operation operation,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resource = type switch
        {
            ExaminedNormalListModelType.Entry => "entries",
            ExaminedNormalListModelType.Article when operation == Operation.None => "articles",
            ExaminedNormalListModelType.Video => "videos",
            ExaminedNormalListModelType.Tag => "tags",
            ExaminedNormalListModelType.Periphery => "peripheries",
            _ => null
        };
        if (resource is null || objectId <= 0 || (type != ExaminedNormalListModelType.Article && operation == Operation.None))
        {
            return SdkResult<bool>.Fail("EXAMINE_REVOKE_INVALID", "找不到要撤销的编辑区块");
        }

        var path = $"api/{resource}/RevokeExamine";
        string? userId = null;
        try
        {
            userId = await currentUserAccessor.GetCurrentUserIdAsync(cancellationToken);
            if (string.IsNullOrEmpty(userId))
            {
                return SdkResult<bool>.Fail("EXAMINE_REVOKE_UNAUTHORIZED", "请登录后再撤销编辑");
            }

            var result = await PostAsJsonAsync<RevokeExamineModel, Result>(path,
                new RevokeExamineModel { Id = objectId, ExamineType = operation }, cancellationToken);
            return result is { Successful: true }
                ? SdkResult<bool>.Ok(true)
                : SdkResult<bool>.Fail("EXAMINE_REVOKE_FAILED", result?.Error ?? "撤销编辑失败");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogError(ex, "撤销编辑失败。Path={Path}; BaseAddress={BaseAddress}; ErrorCode={ErrorCode}",
                path, HttpClient.BaseAddress, "EXAMINE_REVOKE_EXCEPTION");
            return SdkFailure.FromException<bool>(ex, "EXAMINE_REVOKE_EXCEPTION", "撤销编辑时发生异常");
        }
        finally
        {
            if (!string.IsNullOrEmpty(userId))
            {
                userCache.Invalidate(HttpClient.BaseAddress, userId);
                userCache.InvalidateReviewQueue(HttpClient.BaseAddress);
            }
        }
    }

    public async Task<SdkResult<bool>> SubmitHomeBannerAsync(HomeBannerEditModel draft, CancellationToken token = default)
    {
        var userId = await currentUserAccessor.GetCurrentUserIdAsync(token);
        if (string.IsNullOrWhiteSpace(userId)) return SdkResult<bool>.Fail("BANNER_AUTH", "请登录后投稿。");
        try
        {
            var result = await PostAsJsonAsync<HomeBannerEditModel, Result>("api/examines/SubmitHomeBanner", draft, token);
            return result?.Successful == true ? SdkResult<bool>.Ok(true)
                : SdkResult<bool>.Fail("BANNER_SUBMIT", result?.Error ?? "投稿失败");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) { return SdkFailure.FromException<bool>(ex, "BANNER_SUBMIT", "提交横幅时发生异常"); }
        finally
        {
            userCache.Invalidate(HttpClient.BaseAddress, userId);
            userCache.InvalidateReviewQueue(HttpClient.BaseAddress);
        }
    }

    public async Task<SdkResult<bool>> ProcExamineAsync(long id, bool isPassed, string comments = "", CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? userId = null;
        var writeAttempted = false;
        ExamineProcResultModel? result = null;
        try
        {
            userId = await currentUserAccessor.GetCurrentUserIdAsync(cancellationToken);
            writeAttempted = true;
            result = await PostAsJsonAsync<ExamineProcModel, ExamineProcResultModel>(
                "api/examines/proc",
                new ExamineProcModel { Id = id, IsPassed = isPassed, Comments = comments },
                cancellationToken);

            if (result is null || !result.Successful)
            {
                return SdkResult<bool>.Fail("EXAMINE_PROC_FAILED", result?.Error ?? "审核处理失败");
            }

            return SdkResult<bool>.Ok(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogError(ex, "审核处理异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<bool>(ex, "EXAMINE_PROC_EXCEPTION", "审核处理时发生异常");
        }
        finally
        {
            if (writeAttempted)
            {
                userCache.InvalidateExamine(HttpClient.BaseAddress, id);
                userCache.InvalidateReviewQueue(HttpClient.BaseAddress);
                userCache.Invalidate(HttpClient.BaseAddress, userId);
                if (result is not null)
                {
                    userCache.Invalidate(HttpClient.BaseAddress, result.ApplicationUserId);
                }
            }
        }
    }

    public async Task<SdkResult<bool>> EditReviewStateAsync(long[] examineIds, EditRecordReviewState state, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? userId = null;
        var writeAttempted = false;
        try
        {
            userId = await currentUserAccessor.GetCurrentUserIdAsync(cancellationToken);
            writeAttempted = true;
            var result = await PostAsJsonAsync<EditUserReviewEditRecordStateModel, Result>(
                "api/examines/EditUserReviewEditRecordState",
                new EditUserReviewEditRecordStateModel { ExamineIds = examineIds, State = state },
                cancellationToken);

            if (result is null || !result.Successful)
            {
                return SdkResult<bool>.Fail("EXAMINE_REVIEW_STATE_FAILED", result?.Error ?? "审阅状态修改失败");
            }
            return SdkResult<bool>.Ok(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogError(ex, "审阅状态修改异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<bool>(ex, "EXAMINE_REVIEW_STATE_EXCEPTION", "审阅状态修改时发生异常");
        }
        finally
        {
            if (writeAttempted)
            {
                userCache.Invalidate(HttpClient.BaseAddress, userId);
            }
        }
    }

    public async Task<SdkResult<bool>> EditUserMonitorsAsync(int[] ids, bool inMonitor, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? userId = null;
        var writeAttempted = false;
        try
        {
            userId = await currentUserAccessor.GetCurrentUserIdAsync(cancellationToken);
            writeAttempted = true;
            var result = await PostAsJsonAsync<EditUserMonitorsModel, Result>(
                "api/examines/EditUserMonitors",
                new EditUserMonitorsModel { Ids = ids, InMonitor = inMonitor },
                cancellationToken);

            if (result is null || !result.Successful)
            {
                return SdkResult<bool>.Fail("EXAMINE_MONITOR_FAILED", result?.Error ?? "监控设置修改失败");
            }
            return SdkResult<bool>.Ok(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogError(ex, "监控设置修改异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<bool>(ex, "EXAMINE_MONITOR_EXCEPTION", "监控设置修改时发生异常");
        }
        finally
        {
            if (writeAttempted)
            {
                userCache.Invalidate(HttpClient.BaseAddress, userId);
            }
        }
    }

}
