using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Favorites;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;

namespace CnGalWebSite.SDK.MainSite.Queries;

public sealed class FavoriteFolderQueryService(
    HttpClient httpClient,
    PublicDataCache publicCache,
    ILogger<FavoriteFolderQueryService> logger) : QueryServiceBase(httpClient), IFavoriteFolderQueryService
{
    private readonly PublicDataCache memoryCache = publicCache.ForSource(httpClient.BaseAddress);

    private static readonly TimeSpan FolderDetailCacheDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan UserFoldersCacheDuration = TimeSpan.FromMinutes(5);

    protected override ILogger Logger => logger;

    public async Task<SdkResult<FavoriteFolderDetailViewModel>> GetFavoriteFolderDetailAsync(long id, CancellationToken cancellationToken = default, AiContentMode aiMode = AiContentMode.None)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = $"main-site:favorite-folder-detail:{id}:{aiMode}";
        if (memoryCache.TryGetValue(cacheKey, out FavoriteFolderDetailViewModel? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<FavoriteFolderDetailViewModel>(cached, cacheRead);
        }

        var path = $"api/favorites/GetView/{id}?aiMode={aiMode}";
        var result = await GetSingleAsync<FavoriteFolderViewModel, FavoriteFolderDetailViewModel>(
            path,
            MapToDetailViewModel,
            "FAVORITE_FOLDER",
            "收藏夹",
            id,
            cancellationToken);

        if (result.Success && result.Data is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            memoryCache.Set(cacheKey, result.Data, FolderDetailCacheDuration, cacheRead);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return memoryCache.CompleteResult(result, cacheRead);
    }

    public async Task<SdkResult<IReadOnlyList<FavoriteFolderSummaryItem>>> GetUserFavoriteFoldersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = $"main-site:user-favorite-folders:{userId}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<FavoriteFolderSummaryItem>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteFolderSummaryItem>>(cached, cacheRead);
        }

        var path = $"api/favorites/GetUserFavoriteFolders/{userId}";
        var result = await GetAsync<IReadOnlyList<FavoriteFolderSummaryItem>>(
            path,
            "FAVORITE_FOLDER",
            "用户收藏夹列表",
            cancellationToken);

        if (result.Success && result.Data is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            memoryCache.Set(cacheKey, result.Data, UserFoldersCacheDuration, cacheRead);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return memoryCache.CompleteResult(result, cacheRead);
    }

    public async Task<SdkResult<IReadOnlyList<FavoriteFolderSummaryItem>>> GetAllUserFavoriteFoldersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = $"main-site:user-all-favorite-folders:{userId}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<FavoriteFolderSummaryItem>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteFolderSummaryItem>>(cached, cacheRead);
        }

        var path = $"api/favorites/ListUserFavoriteFolders?userId={userId}";
        var queryParam = new CnGalWebSite.Core.Models.QueryParameterModel<FavoriteFolderSortField>
        {
            Page = 1,
            ItemsPerPage = 1000, // large enough to get all folders
        };

        try
        {
            using var response = await HttpClient.PostAsJsonAsync(path, queryParam, SdkJsonSerializerOptions.Default, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError(
                    "获取用户全部收藏夹列表失败。Path={Path}; StatusCode={StatusCode}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    path,
                    (int)response.StatusCode,
                    HttpClient.BaseAddress,
                    TrimForLog(responseBody));

                return SdkResult<IReadOnlyList<FavoriteFolderSummaryItem>>.Fail("FAVORITE_FOLDER_ALL_HTTP_FAILED", $"获取全部收藏夹列表失败（HTTP {(int)response.StatusCode})");
            }

            var queryResult = Deserialize<CnGalWebSite.Core.Models.QueryResultModel<FavoriteFolderOverviewModel, FavoriteFolderSortField>>(responseBody);
            IReadOnlyList<FavoriteFolderSummaryItem> data = (queryResult?.Items?.Select(f => new FavoriteFolderSummaryItem
            {
                Id = f.Id,
                Name = f.Name ?? string.Empty,
                BriefIntroduction = f.BriefIntroduction ?? string.Empty,
                MainImage = f.MainImage ?? string.Empty,
                Count = f.Count,
                CreateTime = f.CreateTime,
                IsDefault = f.IsDefault,
                ShowPublicly = f.ShowPublicly,
                IsHidden = f.IsHidden,
            }).ToList() as IReadOnlyList<FavoriteFolderSummaryItem>) ?? [];

            cancellationToken.ThrowIfCancellationRequested();

            memoryCache.Set(cacheKey, data, UserFoldersCacheDuration, cacheRead);
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteFolderSummaryItem>>(data, cacheRead);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogError(ex, "获取用户全部收藏夹列表异常。Path={Path}; BaseAddress={BaseAddress}", path, HttpClient.BaseAddress);
            return SdkFailure.FromException<IReadOnlyList<FavoriteFolderSummaryItem>>(ex, "FAVORITE_FOLDER_ALL_EXCEPTION", "请求全部收藏夹列表时发生异常");
        }
    }

    public Task<SdkResult<EditFormResponse<EditFavoriteFolderViewModel>>> GetFolderFormAsync(long id, long? reEditId, CancellationToken cancellationToken = default) =>
        GetAsync<EditFormResponse<EditFavoriteFolderViewModel>>($"api/favorites/GetEditForm/{id}" +
            (reEditId.HasValue ? $"?reEditId={reEditId}" : ""), "FAVORITE_FOLDER", "收藏夹编辑数据", cancellationToken);

    public async Task<SdkResult<EditFavoriteFolderViewModel>> GetFavoriteFolderForEditAsync(long id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = $"api/favorites/EditFavoriteFolder/{id}";
        return await GetAsync<EditFavoriteFolderViewModel>(
            path,
            "FAVORITE_FOLDER",
            "收藏夹编辑数据",
            cancellationToken);
    }

    public async Task<SdkResult<IReadOnlyList<FavoriteObjectOverviewModel>>> GetFavoriteObjectsAsync(long folderId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = $"main-site:favorite-objects:{folderId}:{page}:{pageSize}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<FavoriteObjectOverviewModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteObjectOverviewModel>>(cached, cacheRead);
        }

        var path = $"api/favorites/ListUserFavoriteObjects?folderId={folderId}";
        var queryParam = new CnGalWebSite.Core.Models.QueryParameterModel<FavoriteObjectSortField>
        {
            Page = page,
            ItemsPerPage = pageSize,
        };

        try
        {
            using var response = await HttpClient.PostAsJsonAsync(path, queryParam, SdkJsonSerializerOptions.Default, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError(
                    "获取收藏对象列表失败。Path={Path}; StatusCode={StatusCode}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    path,
                    (int)response.StatusCode,
                    HttpClient.BaseAddress,
                    TrimForLog(responseBody));

                return SdkResult<IReadOnlyList<FavoriteObjectOverviewModel>>.Fail("FAVORITE_FOLDER_OBJECTS_HTTP_FAILED", $"获取收藏对象列表失败（HTTP {(int)response.StatusCode})");
            }

            var queryResult = Deserialize<CnGalWebSite.Core.Models.QueryResultModel<FavoriteObjectOverviewModel, FavoriteObjectSortField>>(responseBody);
            IReadOnlyList<FavoriteObjectOverviewModel> data = queryResult?.Items?.ToList() ?? [];
            cancellationToken.ThrowIfCancellationRequested();
            memoryCache.Set(cacheKey, data, FolderDetailCacheDuration, cacheRead);
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteObjectOverviewModel>>(data, cacheRead);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogError(ex, "获取收藏对象列表异常。Path={Path}; BaseAddress={BaseAddress}", path, HttpClient.BaseAddress);
            return SdkFailure.FromException<IReadOnlyList<FavoriteObjectOverviewModel>>(ex, "FAVORITE_FOLDER_OBJECTS_EXCEPTION", "请求收藏对象列表时发生异常");
        }
    }

    public async Task<SdkResult<IReadOnlyList<FavoriteFolderOverviewModel>>> GetUserFoldersByFolderIdAsync(long folderId, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = $"main-site:user-folders-by-folder:{folderId}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<FavoriteFolderOverviewModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteFolderOverviewModel>>(cached, cacheRead);
        }

        var path = $"api/favorites/GetUserFavoriteInforFromFolderId/{folderId}";
        var result = await GetAsync<IReadOnlyList<FavoriteFolderOverviewModel>>(
            path,
            "FAVORITE_FOLDER",
            "用户收藏夹列表（按收藏夹ID）",
            cancellationToken);

        if (result.Success && result.Data is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            memoryCache.Set(cacheKey, result.Data, FolderDetailCacheDuration, cacheRead);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return memoryCache.CompleteResult(result, cacheRead);
    }

    private static FavoriteFolderDetailViewModel MapToDetailViewModel(FavoriteFolderViewModel dto)
    {
        var objects = dto.Objects ?? [];
        var userInfo = dto.UserInfor ?? new UserInforViewModel();

        return new FavoriteFolderDetailViewModel
        {
            Id = dto.Id,
            Name = dto.Name ?? string.Empty,
            BriefIntroduction = dto.BriefIntroduction ?? string.Empty,
            MainPicture = dto.MainPicture ?? string.Empty,
            CreateTime = dto.CreateTime,
            LastEditTime = dto.LastEditTime,
            ReaderCount = dto.ReaderCount,
            IsHidden = dto.IsHidden,
            Authority = dto.Authority,
            UserName = userInfo.Name ?? string.Empty,
            UserPhotoPath = userInfo.PhotoPath ?? string.Empty,
            UserId = userInfo.Id ?? string.Empty,
            CreatorRanks = userInfo.Ranks?.ToList() ?? [],
            Entries = objects.Where(o => o.entry != null).Select(o => o.entry!).ToList(),
            Articles = objects.Where(o => o.article != null).Select(o => o.article!).ToList(),
            Videos = objects.Where(o => o.Video != null).Select(o => o.Video!).ToList(),
            Tags = objects.Where(o => o.Tag != null).Select(o => o.Tag!).ToList(),
            Peripheries = objects.Where(o => o.periphery != null).Select(o => o.periphery!).ToList(),
        };
    }

    public async Task<SdkResult<IReadOnlyList<FavoriteFolderOverviewModel>>> GetRelateFavoriteFoldersAsync(FavoriteObjectType type, long id, CancellationToken cancellationToken = default)
    {
        var cacheRead = await memoryCache.BeginQueryAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = $"main-site:relate-favorite-folders:{(int)type}:{id}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<FavoriteFolderOverviewModel>? cached, cacheRead) && cached is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return memoryCache.Complete<IReadOnlyList<FavoriteFolderOverviewModel>>(cached, cacheRead);
        }

        var path = $"api/favorites/GetRelateFavoriteFolders?type={(int)type}&id={id}";
        var result = await GetAsync<IReadOnlyList<FavoriteFolderOverviewModel>>(
            path,
            "FAVORITE_FOLDER",
            "相关目录",
            cancellationToken);

        if (result.Success && result.Data is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            memoryCache.Set(cacheKey, result.Data, FolderDetailCacheDuration, cacheRead);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return memoryCache.CompleteResult(result, cacheRead);
    }
}
