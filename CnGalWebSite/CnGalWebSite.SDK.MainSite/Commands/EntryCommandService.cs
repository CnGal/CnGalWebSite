using CnGalWebSite.DataModel.ViewModel.Editing;
using System.Text.Json;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.EntryEdit;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class EntryCommandService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<EntryCommandService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor) : EditCommandBase(httpClient, publicCache, EditLayout.Entry, "ENTRY"), IEntryCommandService
{

    protected override ILogger Logger => logger;

    public async Task<SdkResult<EntryEditViewModel>> GetEntryCreateTemplateAsync(EntryType type = EntryType.Game, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var model = new EntryEditViewModel
            {
                IsCreate = true,
                Data = new EstablishEntryViewModel
                {
                    Type = type,
                    Main = { Type = type },
                    AddInfor = { Type = type },
                    Relevances = { Type = type }
                }
            };

            // 获取并初始化各个类型的基础信息模板
            var informations = await GetFromJsonAsync<List<EditInformationModel>>($"api/entries/GetEditInformationModelList?type={(int)type}", cancellationToken);
            if (informations != null)
            {
                foreach (var item in informations)
                {
                    item.Value = null;
                }
                model.Data.AddInfor.Informations = informations;
            }

            return SdkResult<EntryEditViewModel>.Ok(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取词条创建模板异常。Type={Type}; BaseAddress={BaseAddress}", type, HttpClient.BaseAddress);
            return SdkFailure.FromException<EntryEditViewModel>(ex, "ENTRY_CREATE_TEMPLATE_EXCEPTION", "请求词条创建模板时发生异常");
        }
    }

    public Task<SdkResult<EntryEditViewModel>> GetEntryEditAsync(int id, CancellationToken cancellationToken = default, long? reEditId = null, bool statesOnly = false) =>
        ReadEditorAsync<EstablishEntryViewModel, EntryEditViewModel>(id, reEditId, statesOnly,
            form => new() { Form = form, Data = form.Data }, cancellationToken);



    public async Task<SdkResult<EntryEditMetaOptions>> GetEntryEditMetaOptionsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var gamesTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/0", cancellationToken);
            var rolesTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/1", cancellationToken);
            var groupsTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/2", cancellationToken);
            var staffsTask = GetFromJsonAsync<List<string>>("api/entries/GetAllEntries/3", cancellationToken);
            var articlesTask = GetFromJsonAsync<List<string>>("api/articles/GetAllArticles", cancellationToken);
            var videosTask = GetFromJsonAsync<List<string>>("api/videos/GetNames", cancellationToken);
            var lotteriesTask = GetFromJsonAsync<List<string>>("api/lotteries/GetNames", cancellationToken);

            await Task.WhenAll(gamesTask, rolesTask, groupsTask, staffsTask, articlesTask, videosTask, lotteriesTask);

            var model = new EntryEditMetaOptions
            {
                EntryGameItems = gamesTask.Result ?? [],
                EntryRoleItems = rolesTask.Result ?? [],
                EntryGroupItems = groupsTask.Result ?? [],
                EntryStaffItems = staffsTask.Result ?? [],
                ArticleItems = articlesTask.Result ?? [],
                VideoItems = videosTask.Result ?? [],
                LotteryItems = lotteriesTask.Result ?? []
            };

            return SdkResult<EntryEditMetaOptions>.Ok(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取词条候选列表数据异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<EntryEditMetaOptions>(ex, "ENTRY_META_OPTIONS_EXCEPTION", "请求词条候选列表数据时发生异常");
        }
    }

    public async Task<GameRoleResult> SubmitGameWithRolesAsync(GameRoleSubmission request, CancellationToken cancellationToken = default)
    {
        var userId = await currentUserAccessor.GetCurrentUserIdAsync(cancellationToken);
        try
        {
            return await PostAsJsonAsync<GameRoleSubmission, GameRoleResult>(
                "api/entries/SubmitGameWithRoles", request, cancellationToken)
                ?? new(false, "未收到提交结果，请先核对待审核记录。");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "游戏与角色提交结果未知。");
            return new(false, "未确认提交结果，草稿已保留。请先核对待审核记录，避免重复创建。");
        }
        finally
        {
            userCache.Invalidate(HttpClient.BaseAddress, userId);
            userCache.InvalidateReviewQueue(HttpClient.BaseAddress);
        }
    }

    public async Task<SdkResult<long>> SubmitEditAsync(EntryEditRequest request, CancellationToken cancellationToken = default)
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
                using var response = await PostAsJsonRawAsync("api/entries/EstablishEntry", request.Data, cancellationToken);
                var result = await ReadResponseAsync<Result>(response, cancellationToken);

                if (result?.Successful == true && long.TryParse(result.Error, out var newId))
                {
                    return SdkResult<long>.Ok(newId);
                }

                return SdkResult<long>.Fail("ENTRY_CREATE_FAILED", result?.Error ?? "创建词条失败");
            }
            return await SubmitSectionsAsync(request.Data, request.Submission, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "提交词条编辑数据异常。IsCreate={IsCreate}; BaseAddress={BaseAddress}", request.IsCreate, HttpClient.BaseAddress);
            return SdkFailure.FromException<long>(ex, "ENTRY_SUBMIT_EXCEPTION", "提交词条数据时发生异常");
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

    public async Task<SdkResult<IReadOnlyList<EditInformationModel>>> GetInformationFieldsAsync(EntryType type, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var informations = await GetFromJsonAsync<List<EditInformationModel>>($"api/entries/GetEditInformationModelList?type={(int)type}", cancellationToken);
            return SdkResult<IReadOnlyList<EditInformationModel>>.Ok(informations ?? []);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取词条基础信息字段列表异常。Type={Type}; BaseAddress={BaseAddress}", type, HttpClient.BaseAddress);
            return SdkFailure.FromException<IReadOnlyList<EditInformationModel>>(ex, "ENTRY_INFORMATION_FIELDS_EXCEPTION", "请求词条基础信息字段列表时发生异常");
        }
    }

}
