using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.ArticleEdit;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class ArticleCommandService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<ArticleCommandService> logger,
    ExamineUserCache userCache,
    ICurrentUserAccessor currentUserAccessor) : EditCommandBase(httpClient, publicCache, EditLayout.Article, "ARTICLE"), IArticleCommandService
{

    protected override ILogger Logger => logger;

    public Task<SdkResult<ArticleEditViewModel>> GetArticleCreateTemplateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var model = new ArticleEditViewModel
            {
                IsCreate = true,
                Data = new CreateArticleViewModel
                {
                    Main = new EditArticleMainViewModel
                    {
                        PubishTime = DateTime.Now
                    }
                }
            };

            return Task.FromResult(SdkResult<ArticleEditViewModel>.Ok(model));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取文章创建模板异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return Task.FromResult(SdkResult<ArticleEditViewModel>.Fail("ARTICLE_CREATE_TEMPLATE_EXCEPTION", "请求文章创建模板时发生异常"));
        }
    }

    public Task<SdkResult<ArticleEditViewModel>> GetArticleEditAsync(long id, CancellationToken cancellationToken = default, long? reEditId = null, bool statesOnly = false) =>
        ReadEditorAsync<CreateArticleViewModel, ArticleEditViewModel>(id, reEditId, statesOnly,
            form => new() { Form = form, Data = form.Data }, cancellationToken);

    public async Task<SdkResult<ArticleEditMetaOptions>> GetArticleEditMetaOptionsAsync(CancellationToken cancellationToken = default)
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

            var model = new ArticleEditMetaOptions
            {
                EntryGameItems = gamesTask.Result ?? [],
                EntryRoleItems = rolesTask.Result ?? [],
                EntryGroupItems = groupsTask.Result ?? [],
                EntryStaffItems = staffsTask.Result ?? [],
                ArticleItems = articlesTask.Result ?? [],
                VideoItems = videosTask.Result ?? []
            };

            return SdkResult<ArticleEditMetaOptions>.Ok(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "获取文章候选列表数据异常。BaseAddress={BaseAddress}", HttpClient.BaseAddress);
            return SdkFailure.FromException<ArticleEditMetaOptions>(ex, "ARTICLE_META_OPTIONS_EXCEPTION", "请求文章候选列表数据时发生异常");
        }
    }

    public async Task<SdkResult<long>> SubmitEditAsync(ArticleEditRequest request, CancellationToken cancellationToken = default)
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
                using var response = await PostAsJsonRawAsync("api/articles/Create", request.Data, cancellationToken);
                var result = await ReadResponseAsync<Result>(response, cancellationToken);

                if (result?.Successful == true && long.TryParse(result.Error, out var newId))
                {
                    return SdkResult<long>.Ok(newId);
                }

                return SdkResult<long>.Fail("ARTICLE_CREATE_FAILED", result?.Error ?? "创建文章失败");
            }
            return await SubmitSectionsAsync(request.Data, request.Submission, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "提交文章编辑数据异常。IsCreate={IsCreate}; BaseAddress={BaseAddress}", request.IsCreate, HttpClient.BaseAddress);
            return SdkFailure.FromException<long>(ex, "ARTICLE_SUBMIT_EXCEPTION", "提交文章数据时发生异常");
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
