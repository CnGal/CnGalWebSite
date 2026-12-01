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
    ICurrentUserAccessor currentUserAccessor) : CommandServiceBase(httpClient, publicCache), IEntryCommandService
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

    public async Task<SdkResult<EntryEditViewModel>> GetEntryEditAsync(int id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            // 并发获取所有编辑部分的当前数据
            var mainTask = GetEntryEditPartAsync<EditMainViewModel>(id, "EditMain", "主要信息", cancellationToken);
            var addInforTask = GetEntryEditPartAsync<EditAddInforViewModel>(id, "EditAddInfor", "附加信息", cancellationToken);
            var mainPageTask = GetEntryEditPartAsync<EditMainPageViewModel>(id, "EditMainPage", "介绍", cancellationToken);
            var imagesTask = GetEntryEditPartAsync<EditImagesViewModel>(id, "EditImages", "图片", cancellationToken);
            var relevancesTask = GetEntryEditPartAsync<EditRelevancesViewModel>(id, "EditRelevances", "关联内容", cancellationToken);
            var tagsTask = GetEntryEditPartAsync<EditEntryTagViewModel>(id, "EditTags", "标签", cancellationToken);
            var audioTask = GetEntryEditPartAsync<EditAudioViewModel>(id, "EditAudio", "音频", cancellationToken);
            var websiteTask = GetEntryEditPartAsync<EditEntryWebsiteViewModel>(id, "EditWebsite", "官方网站", cancellationToken);

            await Task.WhenAll(mainTask, addInforTask, mainPageTask, imagesTask, relevancesTask, tagsTask, audioTask, websiteTask);
            cancellationToken.ThrowIfCancellationRequested();

            // 任一分块失败都不能用空模型继续编辑，否则提交时可能覆盖原有数据。
            SdkErrorModel?[] errors = [mainTask.Result.Error, addInforTask.Result.Error,
                mainPageTask.Result.Error, imagesTask.Result.Error, relevancesTask.Result.Error,
                tagsTask.Result.Error, audioTask.Result.Error, websiteTask.Result.Error];
            if (errors.FirstOrDefault(error => error is not null) is { } error)
                return SdkResult<EntryEditViewModel>.Fail(error.Code, error.Message, error.StatusCode);

            var model = new EntryEditViewModel
            {
                IsCreate = false,
                Data = new EstablishEntryViewModel
                {
                    Main = mainTask.Result.Data!,
                    AddInfor = addInforTask.Result.Data!,
                    MainPage = mainPageTask.Result.Data!,
                    Images = imagesTask.Result.Data!,
                    Relevances = relevancesTask.Result.Data!,
                    Tags = tagsTask.Result.Data!,
                    Audio = audioTask.Result.Data!,
                    Website = websiteTask.Result.Data!
                }
            };

            // 确保类型统一
            model.Data.Type = model.Data.Main.Type;
            model.Data.Id = id;
            model.Data.Name = model.Data.Main.Name;

            return SdkResult<EntryEditViewModel>.Ok(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取词条编辑数据异常。EntryId={EntryId}; BaseAddress={BaseAddress}", id, HttpClient.BaseAddress);
            return SdkFailure.FromException<EntryEditViewModel>(ex, "ENTRY_EDIT_QUERY_EXCEPTION", "请求词条编辑数据时发生异常");
        }
    }

    private async Task<SdkResult<T>> GetEntryEditPartAsync<T>(int id, string action, string section, CancellationToken cancellationToken)
        where T : class
    {
        var path = $"api/entries/{action}/{id}";
        SdkResult<T> result;
        Exception? failure = null;
        try
        {
            var data = await GetFromJsonAsync<T>(path, cancellationToken);
            if (data is not null) return SdkResult<T>.Ok(data);
            result = SdkResult<T>.Fail("ENTRY_EDIT_QUERY_EMPTY_RESPONSE", "接口未返回编辑数据", 200);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // 兼容旧 API：锁定也会返回 404，不能断言词条已被删除。
            result = SdkResult<T>.Fail("ENTRY_EDIT_QUERY_NOT_FOUND", "未找到可用的编辑数据，词条可能不存在、不可见或该部分暂时锁定", 404);
        }
        catch (Exception ex)
        {
            failure = ex;
            result = SdkFailure.FromException<T>(ex, "ENTRY_EDIT_QUERY_EXCEPTION", "请求编辑数据时发生异常");
        }

        var error = result.Error!;
        var expected = error.StatusCode is >= 400 and < 500
            || error.Code.EndsWith("_TIMEOUT", StringComparison.Ordinal)
            || error.Code.EndsWith("_UNAVAILABLE", StringComparison.Ordinal);
        logger.Log(expected ? LogLevel.Warning : LogLevel.Error, expected ? null : failure,
            "获取词条编辑分块失败。EntryId={EntryId}; Section={Section}; Path={Path}; StatusCode={StatusCode}; ErrorCode={ErrorCode}; BaseAddress={BaseAddress}",
            id, section, path, error.StatusCode, error.Code, HttpClient.BaseAddress);
        return SdkResult<T>.Fail(error.Code, $"{section}：{error.Message}", error.StatusCode);
    }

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
            var tagsTask = GetFromJsonAsync<List<string>>("api/tags/GetAllTags", cancellationToken);
            var videosTask = GetFromJsonAsync<List<string>>("api/videos/GetNames", cancellationToken);
            var lotteriesTask = GetFromJsonAsync<List<string>>("api/lotteries/GetNames", cancellationToken);

            await Task.WhenAll(gamesTask, rolesTask, groupsTask, staffsTask, articlesTask, tagsTask, videosTask, lotteriesTask);

            var model = new EntryEditMetaOptions
            {
                EntryGameItems = gamesTask.Result ?? [],
                EntryRoleItems = rolesTask.Result ?? [],
                EntryGroupItems = groupsTask.Result ?? [],
                EntryStaffItems = staffsTask.Result ?? [],
                ArticleItems = articlesTask.Result ?? [],
                TagItems = tagsTask.Result ?? [],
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
            else
            {
                // 对于已有词条的更新，必须拆分为8个分块分别调用接口，以此复用后端的各分块审核流
                var errors = new List<string>();

                var responses = await Task.WhenAll(
                    SubmitPartAsync("api/entries/EditMain", request.Data.Main, cancellationToken),
                    SubmitPartAsync("api/entries/EditAddInfor", request.Data.AddInfor, cancellationToken),
                    SubmitPartAsync("api/entries/EditMainPage", request.Data.MainPage, cancellationToken),
                    SubmitPartAsync("api/entries/EditImages", request.Data.Images, cancellationToken),
                    SubmitPartAsync("api/entries/EditRelevances", request.Data.Relevances, cancellationToken),
                    SubmitPartAsync("api/entries/EditTags", request.Data.Tags, cancellationToken),
                    SubmitPartAsync("api/entries/EditAudio", request.Data.Audio, cancellationToken),
                    SubmitPartAsync("api/entries/EditWebsite", request.Data.Website, cancellationToken)
                );

                foreach (var res in responses)
                {
                    if (res?.Successful != true)
                    {
                        errors.Add(res?.Error ?? "某个部分保存失败");
                    }
                }

                if (errors.Count > 0)
                {
                    return SdkResult<long>.Fail("ENTRY_EDIT_PARTIAL_FAILED", string.Join("；", errors));
                }

                return SdkResult<long>.Ok(request.Data.Id); // 此时 Data.Id 就是原词条的 Id
            }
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

    private Task<Result?> SubmitPartAsync<T>(string path, T model, CancellationToken cancellationToken)
    {
        return PostAsJsonAsync<T, Result>(path, model, cancellationToken);
    }
}
