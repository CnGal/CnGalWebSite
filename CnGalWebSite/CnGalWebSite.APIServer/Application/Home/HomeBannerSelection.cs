using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Home;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CnGalWebSite.APIServer.Application.Home;

public static class HomeBannerSelection
{
    // Select the newest effective version before checking visibility. Removing a
    // published banner must never resurrect an older campaign for the same game.
    public static IEnumerable<Carousel> Current(IEnumerable<Carousel> rows, DateTime now)
    {
        var seen = new HashSet<int>();
        foreach (var row in rows.Where(x => x.Type == CarouselType.Home && (x.PublishAt == null || x.PublishAt <= now))
            .OrderByDescending(x => x.PublishAt).ThenByDescending(x => x.Priority).ThenByDescending(x => x.Id))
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
        bool Special(Carousel c) => c.PinStartAt <= now && now < c.PinEndAt;
        var result = new List<PublishedBanner>();
        var images = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in Current(rows, now).OrderByDescending(Special)
            .ThenBy(c => Special(c) ? c.PinStartAt : null))
        {
            if (c.GameEntryId is int id && !games.ContainsKey(id)) continue;
            var image = imagePath(c.Image);
            if (string.IsNullOrWhiteSpace(image) || !images.Add(image)) continue;
            var pinned = result.Count < 3;
            result.Add(new PublishedBanner
            {
                Id = c.Id, GameEntryId = c.GameEntryId,
                GameName = c.GameEntryId is int game ? games[game] : c.Note,
                Image = image, Link = PublicLink(c.Link), Note = c.Note, Type = c.Type,
                IsPinned = pinned, IsSpecial = pinned && Special(c),
                Priority = pinned ? 3 - result.Count : 0
            });
        }
        return result;
    }

    public static List<CarouselViewModel> Draw(List<PublishedBanner> ranked, Random random)
    {
        var pool = ranked.Where(x => !x.IsPinned).ToArray();
        random.Shuffle(pool);
        return ranked.Where(x => x.IsPinned).Concat(pool.Take(3)).Cast<CarouselViewModel>().ToList();
    }

    public static string ValidateSchedule(BannerSchedule schedule, DateTime? publishAt,
        IReadOnlyCollection<Carousel> others, int? gameId, DateTime now, bool visible = true)
    {
        if (gameId.HasValue && publishAt.HasValue &&
            others.Any(x => x.GameEntryId == gameId && x.PublishAt == publishAt))
            return "该游戏此时已有排期。";
        if (schedule.PinStartAt == null && schedule.PinEndAt == null) return null;
        if (schedule.PinStartAt is not DateTime start || schedule.PinEndAt is not DateTime end || end <= start)
            return "请填写有效的置顶起止时间。";
        if (publishAt >= end) return "置顶结束时间须晚于上线时间。";
        if (!visible || end <= now) return null;

        // A release week may already have begun. Count only the part of each
        // interval when its banner is live, including replacement by an unpinned version.
        if (publishAt > start) start = publishAt.Value;
        if (start < now) start = now;
        var changes = others.Where(c => c.Priority >= 0 && c.PinStartAt < end && c.PinEndAt > start)
            .Select(c => c.PublishAt > c.PinStartAt ? c.PublishAt.Value : c.PinStartAt.Value)
            .Where(t => t > start && t < end).Append(start).Distinct();
        foreach (var t in changes)
        {
            if (gameId.HasValue && others.Any(c => c.GameEntryId == gameId && c.PublishAt <= t &&
                (publishAt == null || c.PublishAt > publishAt))) continue;
            if (Current(others, t).Count(c => (!gameId.HasValue || c.GameEntryId != gameId)
                && c.PinStartAt <= t && t < c.PinEndAt) >= 3)
                return "该时段的三个置顶位已满，请调整时间。";
        }
        return null;
    }
}
