using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.DataModel.ViewModel;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.EditRecords;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Peripheries;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.DataModel.ViewModel.Videos;
using CnGalWebSite.Extensions;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Queries;

public sealed class ExamineQueryService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<ExamineQueryService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor)
    : QueryServiceBase(httpClient), IExamineQueryService
{
    private readonly PublicDataCache memoryCache = publicCache.ForSource(httpClient.BaseAddress);

    protected override ILogger Logger => logger;

    private static readonly TimeSpan ListCacheDuration = TimeSpan.FromMinutes(2);

    private Task<SdkResult<QueryResultModel<T, TSort>>> QueryListAsync<T, TSort>(
        string apiPath,
        string errorDomain,
        string displayName,
        QueryParameterModel<TSort> parameter,
        CancellationToken cancellationToken) where T : class where TSort : struct, Enum
    {
        // 固定请求参数，避免等待身份期间调用方修改参数，导致键与请求体不一致。
        var query = new QueryParameterModel<TSort>
        {
            Page = parameter.Page,
            ItemsPerPage = parameter.ItemsPerPage,
            SearchText = parameter.SearchText,
            Sorts = parameter.Sorts?.ToArray()!
        };
        var queryHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(query, SdkJsonSerializerOptions.Default)));
        var requestKey = ExamineCacheKeys.List<TSort>(apiPath, queryHash);
        return WithIdentityAsync((scope, token) => userCache.GetOrCreateAsync(
            HttpClient.BaseAddress, scope, requestKey,
            loadToken => LoadListAsync<T, TSort>(apiPath, errorDomain, displayName, query, loadToken), token,
            apiPath.StartsWith("api/examines/ListExamines", StringComparison.Ordinal) ? userCache.GetReviewQueueGeneration(HttpClient.BaseAddress) : null), cancellationToken);
    }

    private async Task<SdkResult<QueryResultModel<T, TSort>>> LoadListAsync<T, TSort>(
        string apiPath,
        string errorDomain,
        string displayName,
        QueryParameterModel<TSort> parameter,
        CancellationToken cancellationToken) where T : class where TSort : struct, Enum
    {
        try
        {
            using var response = await HttpClient.PostAsJsonAsync(apiPath, parameter, SdkJsonSerializerOptions.Default, cancellationToken);

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError(
                    "{DisplayName}列表接口请求失败。Path={Path}; StatusCode={StatusCode}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    displayName, apiPath, (int)response.StatusCode, HttpClient.BaseAddress, TrimForLog(body));
                return SdkResult<QueryResultModel<T, TSort>>.Fail(
                    $"{errorDomain}_HTTP_FAILED",
                    $"获取{displayName}列表失败（HTTP {(int)response.StatusCode}）");
            }

            try
            {
                var result = Deserialize<QueryResultModel<T, TSort>>(body);
                cancellationToken.ThrowIfCancellationRequested();
                return SdkResult<QueryResultModel<T, TSort>>.Ok(result!);
            }
            catch (System.Text.Json.JsonException ex)
            {
                Logger.LogError(ex,
                    "{DisplayName}列表反序列化失败。Path={Path}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    displayName, apiPath, HttpClient.BaseAddress, TrimForLog(body));
                return SdkResult<QueryResultModel<T, TSort>>.Fail(
                    $"{errorDomain}_DESERIALIZE_FAILED",
                    $"{displayName}列表数据格式不兼容");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 调用方取消直接传播；HTTP 超时仍走既有失败结果。
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex,
                "获取{DisplayName}列表异常。Path={Path}; BaseAddress={BaseAddress}",
                displayName, apiPath, HttpClient.BaseAddress);
            return SdkFailure.FromException<QueryResultModel<T, TSort>>(ex,
                $"{errorDomain}_EXCEPTION",
                $"请求{displayName}列表时发生异常");
        }
    }

    public Task<SdkResult<List<BannerGame>>> SearchBannerGamesAsync(string query, CancellationToken token = default) =>
        GetAsync<List<BannerGame>>($"api/examines/SearchBannerGames?query={Uri.EscapeDataString(query)}", "BANNER_SEARCH", "搜索游戏", token);

    public Task<SdkResult<BannerGame>> GetBannerGameAsync(int id, CancellationToken token = default) =>
        GetAsync<BannerGame>($"api/examines/GetBannerGame?id={id}", "BANNER_GAME", "游戏发行信息", token);

    public Task<SdkResult<PublishedBanners>> ListPublishedBannersAsync(int page, CancellationToken token = default) =>
        GetAsync<PublishedBanners>($"api/banners/ListPublished?page={page}", "BANNER_LIST", "已上线横幅", token);

    // ─── 审核列表 ───

    public Task<SdkResult<bool>> GetExamineAccessAsync(CancellationToken cancellationToken = default)
        => WithIdentityAsync((_, token) => GetAsync<bool>(
            "api/examines/GetExamineAccess", "EXAMINE_ACCESS", "审核列表权限", token), cancellationToken);

    public Task<SdkResult<QueryResultModel<ExamineOverviewModel, ExamineSortField>>> GetExaminesAsync(
        QueryParameterModel<ExamineSortField> parameter, CancellationToken cancellationToken = default, bool bannersOnly = false)
        => QueryListAsync<ExamineOverviewModel, ExamineSortField>(
            bannersOnly ? "api/examines/ListExamines?bannersOnly=true" : "api/examines/ListExamines",
            "EXAMINE", "审核", parameter, cancellationToken);

    // ─── 审阅记录列表 ───

    public Task<SdkResult<QueryResultModel<UserReviewEditRecordOverviewModel, UserReviewEditRecordSortField>>> GetUserReviewEditRecordsAsync(
        QueryParameterModel<UserReviewEditRecordSortField> parameter, CancellationToken cancellationToken = default)
        => QueryListAsync<UserReviewEditRecordOverviewModel, UserReviewEditRecordSortField>("api/examines/ListUserReviewEditRecords", "EXAMINE_REVIEW", "审阅记录", parameter, cancellationToken);

    // ─── 用户监控列表 ───

    public Task<SdkResult<QueryResultModel<UserMonitorOverviewModel, UserMonitorSortField>>> GetUserMonitorsAsync(
        QueryParameterModel<UserMonitorSortField> parameter, CancellationToken cancellationToken = default)
        => QueryListAsync<UserMonitorOverviewModel, UserMonitorSortField>("api/examines/ListUserMonitors", "EXAMINE_MONITOR", "监控", parameter, cancellationToken);

    // ─── 用户内容中心概览 ───

    public Task<SdkResult<UserContentCenterViewModel>> GetUserContentCenterAsync(
        CancellationToken cancellationToken = default)
    {
        return WithIdentityAsync((scope, cancellation) => userCache.GetOrCreateAsync(
            HttpClient.BaseAddress,
            scope,
            ExamineCacheKeys.ContentCenter,
            token => GetAsync<UserContentCenterViewModel>(
                "api/examines/GetUserContentCenterView",
                "EXAMINE_CONTENT_CENTER",
                "用户内容中心",
                token),
            cancellation, userCache.GetReviewQueueGeneration(HttpClient.BaseAddress)), cancellationToken);
    }

    public Task<SdkResult<List<UserPendingDataModel>>> GetUserPendingDataAsync(
        CancellationToken cancellationToken = default)
        => WithIdentityAsync((_, token) => GetAsync<List<UserPendingDataModel>>(
            "api/space/GetUserPendingData", "EXAMINE_PENDING_PREVIEWS", "待审核编辑预览", token), cancellationToken);

    // ─── 编辑记录概览 ───

    public async Task<SdkResult<ExaminesOverviewViewModel>> GetExaminesOverviewAsync(
        long examineId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = ExamineCacheKeys.Overview(examineId);
        if (memoryCache.TryGetValue(cacheKey, out ExaminesOverviewViewModel? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return SdkResult<ExaminesOverviewViewModel>.Ok(cached);
        }

        var result = await GetAsync<ExaminesOverviewViewModel>(
            $"api/examines/GetExaminesOverview/{examineId}",
            "EXAMINE_OVERVIEW",
            "编辑记录概览",
            cancellationToken);

        if (result.Success && result.Data is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            memoryCache.Set(cacheKey, result.Data, ListCacheDuration, cacheRead);
        }

        return result;
    }

    // ─── 已通过记录的历史对比 ───

    public async Task<SdkResult<EditRecordComparison>> GetApprovedExamineComparisonAsync(
        long examineId, CancellationToken cancellationToken = default)
    {
        var overviewResult = await GetExaminesOverviewAsync(examineId, cancellationToken);
        if (!overviewResult.Success || overviewResult.Data is null)
        {
            return SdkResult<EditRecordComparison>.Fail(
                overviewResult.Error?.Code ?? "EXAMINE_COMPARISON_OVERVIEW",
                overviewResult.Error?.Message ?? "无法加载编辑记录概览。",
                overviewResult.Error?.StatusCode);
        }

        var records = overviewResult.Data.Examines
            .Where(record => record.Id > 0)
            .OrderBy(record => record.PassedTime)
            .ThenBy(record => record.Id)
            .ToList();
        var index = records.FindIndex(record => record.Id == examineId);
        if (index < 0)
        {
            return SdkResult<EditRecordComparison>.Fail(
                "EXAMINE_COMPARISON_NOT_FOUND", "无法找到该审核记录所属的已通过历史。");
        }
        // 首个版本以空内容作为基准，完整展示该版本新增的内容。
        var contrastId = index == 0 ? 0 : records[index - 1].Id;
        return await GetEditRecordComparisonAsync(
            overviewResult.Data.Type, contrastId, examineId, cancellationToken);
    }

    // ─── 单条审核详情 ───

    public Task<SdkResult<ExamineViewModel>> GetExamineDetailAsync(
        long examineId, CancellationToken cancellationToken = default)
        => WithIdentityAsync((scope, token) => GetExamineDetailAsync(examineId, scope, token), cancellationToken);

    public async Task<SdkResult<ExamineViewModel>> RefreshExamineDetailAsync(
        long examineId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        userCache.InvalidateExamine(HttpClient.BaseAddress, examineId);
        return await GetExamineDetailAsync(examineId, cancellationToken);
    }

    private Task<SdkResult<ExamineViewModel>> GetExamineDetailAsync(
        long examineId, CurrentUserCacheScope? scope, CancellationToken cancellationToken)
    {
        return userCache.GetOrCreateAsync(
            HttpClient.BaseAddress,
            scope,
            ExamineCacheKeys.Detail(examineId),
            token => GetAsync<ExamineViewModel>(
                $"api/examines/GetExamineView/{examineId}",
                "EXAMINE_DETAIL",
                "审核详情",
                token),
            cancellationToken, userCache.GetExamineGeneration(HttpClient.BaseAddress, examineId),
            shouldCache: detail => detail.Banner == null);
    }

    public async Task<SdkResult<EditRecordComparison>> GetEditRecordComparisonAsync(
        ExaminedNormalListModelType type, long contrastId, long currentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (contrastId < 0 || currentId <= 0)
            return SdkResult<EditRecordComparison>.Fail("EXAMINE_COMPARISON_RANGE", "请选择有效的版本");

        var suffix = $"GetContrastEditRecordViews/{contrastId}/{currentId}";
        var result = await (type switch
        {
            ExaminedNormalListModelType.Entry => GetSingleAsync<EntryContrastEditRecordViewModel, EditRecordComparison>(
                $"api/entries/{suffix}",
                m => Compare(m.ContrastId, m.CurrentId,
                    RecordContentMapper.Map(m.ContrastModel, isEmptyBaseline: m.ContrastId == 0), RecordContentMapper.Map(m.CurrentModel)),
                "EXAMINE_COMPARISON", "历史版本对比", contrastId, cancellationToken),
            ExaminedNormalListModelType.Article => GetSingleAsync<ArticleContrastEditRecordViewModel, EditRecordComparison>(
                $"api/articles/{suffix}",
                m => Compare(m.ContrastId, m.CurrentId,
                    RecordContentMapper.Map(m.ContrastModel, isEmptyBaseline: m.ContrastId == 0), RecordContentMapper.Map(m.CurrentModel)),
                "EXAMINE_COMPARISON", "历史版本对比", contrastId, cancellationToken),
            ExaminedNormalListModelType.Tag => GetSingleAsync<TagContrastEditRecordViewModel, EditRecordComparison>(
                $"api/tags/{suffix}",
                m => Compare(m.ContrastId, m.CurrentId,
                    RecordContentMapper.Map(m.ContrastModel, isEmptyBaseline: m.ContrastId == 0), RecordContentMapper.Map(m.CurrentModel)),
                "EXAMINE_COMPARISON", "历史版本对比", contrastId, cancellationToken),
            ExaminedNormalListModelType.Periphery => GetSingleAsync<PeripheryContrastEditRecordViewModel, EditRecordComparison>(
                $"api/peripheries/{suffix}",
                m => Compare(m.ContrastId, m.CurrentId,
                    RecordContentMapper.Map(m.ContrastModel, isEmptyBaseline: m.ContrastId == 0), RecordContentMapper.Map(m.CurrentModel)),
                "EXAMINE_COMPARISON", "历史版本对比", contrastId, cancellationToken),
            ExaminedNormalListModelType.Video => GetSingleAsync<VideoContrastEditRecordViewModel, EditRecordComparison>(
                $"api/videos/{suffix}",
                m => Compare(m.ContrastId, m.CurrentId,
                    RecordContentMapper.Map(m.ContrastModel, isEmptyBaseline: m.ContrastId == 0), RecordContentMapper.Map(m.CurrentModel)),
                "EXAMINE_COMPARISON", "历史版本对比", contrastId, cancellationToken),
            _ => Task.FromResult(SdkResult<EditRecordComparison>.Fail(
                "EXAMINE_COMPARISON_TYPE", "该类型不支持历史版本对比"))
        });
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static EditRecordComparison Compare(long contrastId, long currentId,
        CnGalWebSite.DataModel.ViewModel.Admin.ExaminePreDataModel before,
        CnGalWebSite.DataModel.ViewModel.Admin.ExaminePreDataModel after) => new()
    {
        ContrastId = contrastId,
        CurrentId = currentId,
        Before = ExaminePreviewMapper.FromPreData(before),
        After = ExaminePreviewMapper.FromPreData(after)
    };

    private async Task<SdkResult<T>> WithIdentityAsync<T>(
        Func<CurrentUserCacheScope?, CancellationToken, Task<SdkResult<T>>> query,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scope = await currentUserAccessor.GetCacheScopeAsync(cancellationToken);
            using var linked = scope?.IdentityChanged.CanBeCanceled == true
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, scope.IdentityChanged)
                : null;
            try
            {
                scope?.IdentityChanged.ThrowIfCancellationRequested();
                var result = await query(scope, linked?.Token ?? cancellationToken);
                scope?.IdentityChanged.ThrowIfCancellationRequested();
                if (!result.Success) cancellationToken.ThrowIfCancellationRequested();
                return result;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && scope?.IdentityChanged.IsCancellationRequested == true)
            {
                // 身份或令牌变更后重新取得快照，整个查询（包括双版本对比）最多重试一次。
            }
        }
        return SdkResult<T>.Fail("EXAMINE_AUTH_CONTEXT_CHANGED", "登录状态已变更，请重新加载");
    }

    // ─── 词条编辑记录列表 ───

    public async Task<SdkResult<EntryEditRecordPreview>> GetEntryEditRecordPreviewAsync(
        int entryId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = ExamineCacheKeys.EntryEditRecords(entryId);
        if (memoryCache.TryGetValue(cacheKey, out EntryEditRecordPreview? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete(cached, cacheRead);
        }

        var result = await GetAsync<EntryEditRecordPreview>(
            $"api/entries/GetEntryEditRecordPreview/{entryId}",
            "ENTRY_EDIT_RECORDS",
            "词条编辑记录",
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        if (result.Success && result.Data is not null)
        {
            memoryCache.Set(cacheKey, result.Data, ListCacheDuration, cacheRead);
        }

        return memoryCache.CompleteResult(result, cacheRead);
    }

    // ─── 文章编辑记录列表 ───

    public async Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetArticleEditRecordsAsync(
        long articleId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = ExamineCacheKeys.ArticleEditRecords(articleId);
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<ExaminedNormalListModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(cached);
        }

        var result = await GetAsync<EditArticleInforBindModel>(
            $"api/articles/GetArticleEditInforBindModel/{articleId}",
            "ARTICLE_EDIT_RECORDS",
            "文章编辑记录",
            cancellationToken);

        if (!result.Success || result.Data is null)
        {
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Fail(
                result.Error?.Code ?? "ARTICLE_EDIT_RECORDS_FAILED",
                result.Error?.Message ?? "获取文章编辑记录失败",
                result.Error?.StatusCode);
        }

        IReadOnlyList<ExaminedNormalListModel> records = result.Data.Examines
            .Where(e => e.IsPassed == true)
            .OrderByDescending(e => e.ApplyTime)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        memoryCache.Set(cacheKey, records, ListCacheDuration, cacheRead);
        cancellationToken.ThrowIfCancellationRequested();
        return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(records);
    }

    // ─── 视频编辑记录列表 ───

    public async Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetVideoEditRecordsAsync(
        long videoId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = ExamineCacheKeys.VideoEditRecords(videoId);
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<ExaminedNormalListModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(cached);
        }

        var result = await GetAsync<EditVideoInforBindModel>(
            $"api/videos/GetEditInforBindModel/{videoId}",
            "VIDEO_EDIT_RECORDS",
            "视频编辑记录",
            cancellationToken);

        if (!result.Success || result.Data is null)
        {
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Fail(
                result.Error?.Code ?? "VIDEO_EDIT_RECORDS_FAILED",
                result.Error?.Message ?? "获取视频编辑记录失败",
                result.Error?.StatusCode);
        }

        IReadOnlyList<ExaminedNormalListModel> records = result.Data.Examines
            .Where(e => e.IsPassed == true)
            .OrderByDescending(e => e.ApplyTime)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        memoryCache.Set(cacheKey, records, ListCacheDuration, cacheRead);
        cancellationToken.ThrowIfCancellationRequested();
        return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(records);
    }

    // ─── 标签编辑记录列表 ───

    public async Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetTagEditRecordsAsync(
        long tagId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = ExamineCacheKeys.TagEditRecords(tagId);
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<ExaminedNormalListModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(cached);
        }

        var result = await GetAsync<EditTagInforBindModel>(
            $"api/tags/GetTagEditInforBindModel/{tagId}",
            "TAG_EDIT_RECORDS",
            "标签编辑记录",
            cancellationToken);

        if (!result.Success || result.Data is null)
        {
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Fail(
                result.Error?.Code ?? "TAG_EDIT_RECORDS_FAILED",
                result.Error?.Message ?? "获取标签编辑记录失败",
                result.Error?.StatusCode);
        }

        IReadOnlyList<ExaminedNormalListModel> records = result.Data.Examines
            .Where(e => e.IsPassed == true)
            .OrderByDescending(e => e.ApplyTime)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        memoryCache.Set(cacheKey, records, ListCacheDuration, cacheRead);
        cancellationToken.ThrowIfCancellationRequested();
        return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(records);
    }

    // ─── 周边编辑记录列表 ───

    public async Task<SdkResult<IReadOnlyList<ExaminedNormalListModel>>> GetPeripheryEditRecordsAsync(
        long peripheryId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = ExamineCacheKeys.PeripheryEditRecords(peripheryId);
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<ExaminedNormalListModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(cached);
        }

        var result = await GetAsync<EditPeripheryInforBindModel>(
            $"api/Peripheries/GetPeripheryEditInforBindModel/{peripheryId}",
            "PERIPHERY_EDIT_RECORDS",
            "周边编辑记录",
            cancellationToken);

        if (!result.Success || result.Data is null)
        {
            return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Fail(
                result.Error?.Code ?? "PERIPHERY_EDIT_RECORDS_FAILED",
                result.Error?.Message ?? "获取周边编辑记录失败",
                result.Error?.StatusCode);
        }

        IReadOnlyList<ExaminedNormalListModel> records = result.Data.Examines
            .Where(e => e.IsPassed == true)
            .OrderByDescending(e => e.ApplyTime)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        memoryCache.Set(cacheKey, records, ListCacheDuration, cacheRead);
        cancellationToken.ThrowIfCancellationRequested();
        return SdkResult<IReadOnlyList<ExaminedNormalListModel>>.Ok(records);
    }
}
