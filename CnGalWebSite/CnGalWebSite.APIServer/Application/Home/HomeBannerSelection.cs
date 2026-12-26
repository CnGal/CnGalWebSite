using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Home;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CnGalWebSite.APIServer.Application.Home;

public static class HomeBannerSelection
{
    internal static readonly DateTime LatestDisplayableUtc = DateTime.MaxValue.AddHours(-8);
    internal static readonly DateTime LatestDefaultPublishUtc = LatestDisplayableUtc.AddDays(-BannerSchedule.DefaultPinDays);

    // Select the newest effective version before checking visibility. Removing a
    // published banner must never resurrect an older campaign for the same game.
    public static IEnumerable<Carousel> Current(IEnumerable<Carousel> rows, DateTime now)
    {
        var seen = new HashSet<int>();
        var published = rows.Where(x => x.Type == CarouselType.Home && (x.PublishAt == null || x.PublishAt <= now));
        foreach (var row in published.OrderByDescending(x => x.PublishAt).ThenByDescending(x => x.Id))
        {
            if (row.GameEntryId is int game && !seen.Add(game)) continue;
            if (row.Priority >= 0) yield return row;
        }
    }

    // Legacy records also contain site-relative paths without a leading slash.
    private static string PublicLink(string link)
    {
        if (string.IsNullOrWhiteSpace(link)) return null;
        link = link.Trim();
        if (link.StartsWith("//", StringComparison.Ordinal)) link = "https:" + link;
        if (!link.StartsWith('/') && !Uri.TryCreate(link, UriKind.Absolute, out _)) link = "/" + link;
        return CnGalWebSite.Extensions.UrlSafety.GetSafeHref(link);
    }

    public static List<PublishedBanner> Rank(IEnumerable<Carousel> rows, DateTime now,
        IReadOnlyDictionary<int, string> games, Func<string, string> imagePath)
    {
        bool Pinned(Carousel c) => c.PinStartAt <= now && now < c.PinEndAt;
        var result = new List<PublishedBanner>();
        var images = new HashSet<string>(StringComparer.Ordinal);
        // 同权重时保留 Current 的上线时间、ID 倒序，随机池不按权重排序。
        foreach (var c in Current(rows, now).OrderByDescending(Pinned)
            .ThenByDescending(c => Pinned(c) ? c.Priority : 0))
        {
            if (c.GameEntryId is int id && !games.ContainsKey(id)) continue;
            var image = imagePath(c.Image);
            if (string.IsNullOrWhiteSpace(image) || !images.Add(image)) continue;
            result.Add(new PublishedBanner
            {
                Id = c.Id, GameEntryId = c.GameEntryId,
                GameName = c.GameEntryId is int game ? games[game] : c.Note,
                Image = image, Link = PublicLink(c.Link), Note = c.Note, Type = c.Type,
                IsPinned = Pinned(c), Priority = c.Priority
            });
        }
        return result;
    }

    public static List<CarouselViewModel> Draw(List<PublishedBanner> ranked, Random random)
    {
        var pool = ranked.Where(x => !x.IsPinned).ToArray();
        random.Shuffle(pool);
        return ranked.Where(x => x.IsPinned).Concat(pool.Take(PublishedBanners.PoolLimit)).Cast<CarouselViewModel>().ToList();
    }

    public static string ValidateSchedule(BannerSchedule schedule)
    {
        if (schedule.PublishAt > LatestDisplayableUtc || schedule.PinStartAt > LatestDisplayableUtc ||
            schedule.PinEndAt > LatestDisplayableUtc)
            return "排期时间超出有效范围。";
        if (schedule.PinStartAt.HasValue || schedule.PinEndAt.HasValue)
        {
            if (schedule.PinStartAt is not DateTime start || schedule.PinEndAt is not DateTime end || end <= start)
                return "请填写有效的置顶起止时间。";
            if (schedule.PublishAt >= end) return "置顶结束时间须晚于上线时间。";
        }
        return null;
    }
}
