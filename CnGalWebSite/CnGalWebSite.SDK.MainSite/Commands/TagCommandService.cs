using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.TagEdit;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class TagCommandService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<TagCommandService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor) : EditCommandBase(httpClient, publicCache, EditLayout.Tag, "TAG"), ITagCommandService
{

    protected override ILogger Logger => logger;

    public Task<SdkResult<TagEditViewModel>> GetTagCreateTemplateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var model = new TagEditViewModel
            {
                IsCreate = true,
                Data = new CreateTagViewModel()
            };

            return Task.FromResult(SdkResult<TagEditViewModel>.Ok(model));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取标签创建模板异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return Task.FromResult(SdkResult<TagEditViewModel>.Fail("TAG_CREATE_TEMPLATE_EXCEPTION", "请求标签创建模板时发生异常"));
        }
    }

    public Task<SdkResult<TagEditViewModel>> GetTagEditAsync(int id, CancellationToken cancellationToken = default, long? reEditId = null, bool statesOnly = false) =>
        ReadEditorAsync<CreateTagViewModel, TagEditViewModel>(id, reEditId, statesOnly,
            form => new() { Form = form, Data = form.Data }, cancellationToken);

    public async Task<SdkResult<TagEditMetaOptions>> GetTagEditMetaOptionsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var tagsTask = GetFromJsonAsync<List<string>>("api/tags/GetAllTags", cancellationToken);
            var entriesTask = GetFromJsonAsync<List<string>>("api/home/GetSearchTipList", cancellationToken);

            await Task.WhenAll(tagsTask, entriesTask);

            var options = new TagEditMetaOptions
            {
                TagItems = tagsTask.Result ?? [],
                EntryItems = entriesTask.Result ?? []
            };

            return SdkResult<TagEditMetaOptions>.Ok(options);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取标签候选列表数据异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<TagEditMetaOptions>(ex, "TAG_META_OPTIONS_EXCEPTION", "请求标签候选列表数据时发生异常");
        }
    }

    public async Task<SdkResult<long>> SubmitEditAsync(TagEditRequest request, CancellationToken cancellationToken = default)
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
                using var response = await PostAsJsonRawAsync("api/tags/CreateTag", request.Data, cancellationToken);
                var result = await ReadResponseAsync<Result>(response, cancellationToken);

                if (result?.Successful == true && long.TryParse(result.Error, out var newId))
                {
                    return SdkResult<long>.Ok(newId);
                }

                return SdkResult<long>.Fail("TAG_CREATE_FAILED", result?.Error ?? "创建标签失败");
            }
            return await SubmitSectionsAsync(request.Data, request.Submission, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "提交标签编辑数据异常。IsCreate={IsCreate}; BaseAddress={BaseAddress}", request.IsCreate, HttpClient.BaseAddress);
            return SdkFailure.FromException<long>(ex, "TAG_SUBMIT_EXCEPTION", "提交标签数据时发生异常");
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

}
