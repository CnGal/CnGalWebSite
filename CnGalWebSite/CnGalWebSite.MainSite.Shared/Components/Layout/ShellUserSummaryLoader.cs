using CnGalWebSite.DataModel.ViewModel.Ranks;
using CnGalWebSite.SDK.MainSite.Abstractions;
using Microsoft.AspNetCore.Http;

namespace CnGalWebSite.MainSite.Shared.Components.Layout;

internal sealed record ShellUserSummary(
    string AvatarUrl,
    string PersonalSignature,
    IReadOnlyList<RankViewModel>? Ranks,
    long UnreadCount);

internal static class ShellUserSummaryLoader
{
    private static readonly object CacheKey = new();

    public static Task<ShellUserSummary> LoadAsync(
        HttpContext? httpContext,
        ISpaceQueryService spaceQueryService,
        string userId,
        CancellationToken cancellationToken)
    {
        if (httpContext is not null)
        {
            if (httpContext.Items.TryGetValue(CacheKey, out var cached) &&
                cached is (string cachedUserId, Task<ShellUserSummary> cachedTask) &&
                string.Equals(cachedUserId, userId, StringComparison.Ordinal))
            {
                return cachedTask.WaitAsync(cancellationToken);
            }

            var task = FetchAsync(spaceQueryService, userId, httpContext.RequestAborted);
            httpContext.Items[CacheKey] = (userId, task);
            return task.WaitAsync(cancellationToken);
        }

        return FetchAsync(spaceQueryService, userId, cancellationToken);
    }

    private static async Task<ShellUserSummary> FetchAsync(
        ISpaceQueryService spaceQueryService,
        string userId,
        CancellationToken cancellationToken)
    {
        var spaceTask = spaceQueryService.GetSpaceDetailAsync(userId, cancellationToken);
        var unreadTask = spaceQueryService.GetUnreadMessageCountAsync(cancellationToken);
        await Task.WhenAll(spaceTask, unreadTask);

        var avatarUrl = string.Empty;
        var personalSignature = string.Empty;
        IReadOnlyList<RankViewModel>? ranks = null;

        var spaceResult = spaceTask.Result;
        if (spaceResult.Success && spaceResult.Data is not null)
        {
            avatarUrl = spaceResult.Data.PhotoPath ?? string.Empty;
            personalSignature = spaceResult.Data.PersonalSignature ?? string.Empty;
            ranks = spaceResult.Data.Ranks;
        }

        var unreadCount = unreadTask.Result.Success ? unreadTask.Result.Data : 0;
        return new ShellUserSummary(avatarUrl, personalSignature, ranks, unreadCount);
    }
}
