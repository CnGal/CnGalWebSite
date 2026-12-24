using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Videos;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.VideoEdit;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class VideoCommandService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<VideoCommandService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor) : EditCommandBase(httpClient, publicCache, EditLayout.Video, "VIDEO"), IVideoCommandService
{

    protected override ILogger Logger => logger;

    public Task<SdkResult<VideoEditViewModel>> GetVideoCreateTemplateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var model = new VideoEditViewModel
            {
                IsCreate = true,
                Data = new CreateVideoViewModel
                {
                    Main = new EditVideoMainViewModel
                    {
                        PubishTime = DateTime.Now
                    }
                }
            };

            return Task.FromResult(SdkResult<VideoEditViewModel>.Ok(model));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取视频创建模板异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return Task.FromResult(SdkResult<VideoEditViewModel>.Fail("VIDEO_CREATE_TEMPLATE_EXCEPTION", "请求视频创建模板时发生异常"));
        }
    }

    public Task<SdkResult<VideoEditViewModel>> GetVideoEditAsync(long id, CancellationToken cancellationToken = default, long? reEditId = null, bool statesOnly = false) =>
        ReadEditorAsync<CreateVideoViewModel, VideoEditViewModel>(id, reEditId, statesOnly,
            form => new() { Form = form, Data = form.Data }, cancellationToken);

    public async Task<SdkResult<VideoEditMetaOptions>> GetVideoEditMetaOptionsAsync(CancellationToken cancellationToken = default)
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

            await Task.WhenAll(gamesTask, rolesTask, groupsTask, staffsTask, articlesTask, videosTask);

            var model = new VideoEditMetaOptions
            {
                EntryGameItems = gamesTask.Result ?? [],
                EntryRoleItems = rolesTask.Result ?? [],
                EntryGroupItems = groupsTask.Result ?? [],
                EntryStaffItems = staffsTask.Result ?? [],
                ArticleItems = articlesTask.Result ?? [],
                VideoItems = videosTask.Result ?? []
            };

            return SdkResult<VideoEditMetaOptions>.Ok(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取视频候选列表数据异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<VideoEditMetaOptions>(ex, "VIDEO_META_OPTIONS_EXCEPTION", "请求视频候选列表数据时发生异常");
        }
    }

    public async Task<SdkResult<long>> SubmitEditAsync(VideoEditRequest request, CancellationToken cancellationToken = default)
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
                using var response = await PostAsJsonRawAsync("api/videos/Create", request.Data, cancellationToken);
                var result = await ReadResponseAsync<Result>(response, cancellationToken);

                if (result?.Successful == true && long.TryParse(result.Error, out var newId))
                {
                    return SdkResult<long>.Ok(newId);
                }

                return SdkResult<long>.Fail("VIDEO_CREATE_FAILED", result?.Error ?? "创建视频失败");
            }
            return await SubmitSectionsAsync(request.Data, request.Submission, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "提交视频编辑数据异常。IsCreate={IsCreate}; BaseAddress={BaseAddress}", request.IsCreate, HttpClient.BaseAddress);
            return SdkFailure.FromException<long>(ex, "VIDEO_SUBMIT_EXCEPTION", "提交视频数据时发生异常");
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
