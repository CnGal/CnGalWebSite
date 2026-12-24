using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Peripheries;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.PeripheryEdit;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class PeripheryCommandService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<PeripheryCommandService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor) : EditCommandBase(httpClient, publicCache, EditLayout.Periphery, "PERIPHERY"), IPeripheryCommandService
{

    protected override ILogger Logger => logger;

    public Task<SdkResult<PeripheryEditViewModel>> GetPeripheryCreateTemplateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var model = new PeripheryEditViewModel
            {
                IsCreate = true,
                Data = new CreatePeripheryViewModel()
            };

            return Task.FromResult(SdkResult<PeripheryEditViewModel>.Ok(model));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取周边创建模板异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return Task.FromResult(SdkResult<PeripheryEditViewModel>.Fail("PERIPHERY_CREATE_TEMPLATE_EXCEPTION", "请求周边创建模板时发生异常"));
        }
    }

    public Task<SdkResult<PeripheryEditViewModel>> GetPeripheryEditAsync(long id, CancellationToken cancellationToken = default, long? reEditId = null, bool statesOnly = false) =>
        ReadEditorAsync<CreatePeripheryViewModel, PeripheryEditViewModel>(id, reEditId, statesOnly,
            form => new() { Form = form, Data = form.Data }, cancellationToken);

    public async Task<SdkResult<PeripheryEditMetaOptions>> GetPeripheryEditMetaOptionsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var gamesTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/0", cancellationToken);
            var rolesTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/1", cancellationToken);
            var groupsTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/2", cancellationToken);
            var staffsTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/3", cancellationToken);
            var peripheriesTask = GetFromJsonAsync<List<string>>("api/peripheries/GetAllPeripheries", cancellationToken);

            await Task.WhenAll(gamesTask, rolesTask, groupsTask, staffsTask, peripheriesTask);

            var model = new PeripheryEditMetaOptions
            {
                EntryGameItems = gamesTask.Result ?? [],
                EntryRoleItems = rolesTask.Result ?? [],
                EntryGroupItems = groupsTask.Result ?? [],
                EntryStaffItems = staffsTask.Result ?? [],
                PeripheryItems = peripheriesTask.Result ?? []
            };

            return SdkResult<PeripheryEditMetaOptions>.Ok(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取周边候选列表数据异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<PeripheryEditMetaOptions>(ex, "PERIPHERY_META_OPTIONS_EXCEPTION", "请求周边候选列表数据时发生异常");
        }
    }

    public async Task<SdkResult<long>> SubmitEditAsync(PeripheryEditRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var writeAttempted = false;
        string? userId = null;
        try
        {
            userId = await currentUserAccessor.GetCurrentUserIdAsync(cancellationToken);
            writeAttempted = true;
            if (request.IsCreate)
            {
                using var response = await PostAsJsonRawAsync("api/peripheries/CreatePeriphery", request.Data, cancellationToken);
                var result = await ReadResponseAsync<Result>(response, cancellationToken);

                if (result?.Successful == true && long.TryParse(result.Error, out var newId))
                {
                    return SdkResult<long>.Ok(newId);
                }

                return SdkResult<long>.Fail("PERIPHERY_CREATE_FAILED", result?.Error ?? "创建周边失败");
            }
            return await SubmitSectionsAsync(request.Data, request.Submission, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "提交周边编辑数据异常。IsCreate={IsCreate}; BaseAddress={BaseAddress}", request.IsCreate, HttpClient.BaseAddress);
            return SdkFailure.FromException<long>(ex, "PERIPHERY_SUBMIT_EXCEPTION", "提交周边数据时发生异常");
        }
        finally
        {
            // 分块写入可能部分成功，异常或取消时服务端结果也可能不确定。
            if (writeAttempted)
            {
                userCache.Invalidate(HttpClient.BaseAddress, userId);
                userCache.InvalidateReviewQueue(HttpClient.BaseAddress);
            }
        }
    }


    public async Task<SdkResult<bool>> CheckIsCollectedAsync(long peripheryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var result = await GetFromJsonAsync<CheckPeripheryIsCollectedModel>(
                $"api/peripheries/CheckPeripheryIsCollected/{peripheryId}", cancellationToken);

            return SdkResult<bool>.Ok(result?.IsCollected ?? false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "检查周边收集状态异常。PeripheryId={PeripheryId}; BaseAddress={BaseAddress}", peripheryId, HttpClient.BaseAddress);
            return SdkFailure.FromException<bool>(ex, "PERIPHERY_CHECK_COLLECTED_EXCEPTION", "检查周边收集状态时发生异常");
        }
    }

    public async Task<SdkResult<bool>> CollectAsync(long peripheryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var result = await PostAsJsonAsync<object, Result>(
                $"api/peripheries/CollectPeriphery/{peripheryId}", null!, cancellationToken);

            if (result is { Successful: true })
            {
                return SdkResult<bool>.Ok(true);
            }

            return SdkResult<bool>.Fail("PERIPHERY_COLLECT_FAILED", result?.Error ?? "收集周边失败");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "收集周边异常。PeripheryId={PeripheryId}; BaseAddress={BaseAddress}", peripheryId, HttpClient.BaseAddress);
            return SdkFailure.FromException<bool>(ex, "PERIPHERY_COLLECT_EXCEPTION", "收集周边时发生异常");
        }
    }

    public async Task<SdkResult<bool>> UnCollectAsync(long peripheryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var result = await PostAsJsonAsync<object, Result>(
                $"api/peripheries/UnCollectPeriphery/{peripheryId}", null!, cancellationToken);

            if (result is { Successful: true })
            {
                return SdkResult<bool>.Ok(true);
            }

            return SdkResult<bool>.Fail("PERIPHERY_UNCOLLECT_FAILED", result?.Error ?? "取消收集周边失败");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "取消收集周边异常。PeripheryId={PeripheryId}; BaseAddress={BaseAddress}", peripheryId, HttpClient.BaseAddress);
            return SdkFailure.FromException<bool>(ex, "PERIPHERY_UNCOLLECT_EXCEPTION", "取消收集周边时发生异常");
        }
    }
}
