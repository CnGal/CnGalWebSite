using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Home;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CnGalWebSite.APIServer.Application.Home;

public static class HomeBannerSelection
{
    private const int PinCapacity = 3;
    internal static readonly DateTime LatestDisplayableUtc = DateTime.MaxValue.AddHours(-8);

    private static IEnumerable<Carousel> NewestFirst(IEnumerable<Carousel> rows) =>
        rows.OrderByDescending(x => x.PublishAt).ThenByDescending(x => x.Priority).ThenByDescending(x => x.Id);

    // Select the newest effective version before checking visibility. Removing a
    // published banner must never resurrect an older campaign for the same game.
    public static IEnumerable<Carousel> Current(IEnumerable<Carousel> rows, DateTime now)
    {
        var seen = new HashSet<int>();
        var published = rows.Where(x => x.Type == CarouselType.Home && (x.PublishAt == null || x.PublishAt <= now));
        foreach (var row in NewestFirst(published))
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
            var pinned = result.Count < PinCapacity;
            result.Add(new PublishedBanner
            {
                Id = c.Id, GameEntryId = c.GameEntryId,
                GameName = c.GameEntryId is int game ? games[game] : c.Note,
                Image = image, Link = PublicLink(c.Link), Note = c.Note, Type = c.Type,
                IsPinned = pinned, IsSpecial = pinned && Special(c),
                Priority = pinned ? PinCapacity - result.Count : 0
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
        if (publishAt > LatestDisplayableUtc || schedule.PinStartAt > LatestDisplayableUtc ||
            schedule.PinEndAt > LatestDisplayableUtc)
            return "排期时间超出有效范围。";
        if (schedule.PinStartAt.HasValue || schedule.PinEndAt.HasValue)
        {
            if (schedule.PinStartAt is not DateTime start || schedule.PinEndAt is not DateTime end || end <= start)
                return "请填写有效的置顶起止时间。";
            if (publishAt >= end) return "置顶结束时间须晚于上线时间。";
        }

        var candidate = new Carousel
        {
            Type = CarouselType.Home, GameEntryId = gameId, PublishAt = publishAt, Priority = visible ? 0 : -1,
            PinStartAt = schedule.PinStartAt, PinEndAt = schedule.PinEndAt
        };
        var replacements = new Dictionary<int, DateTime>();
        var changes = new SortedDictionary<DateTime, int>();
        foreach (var row in NewestFirst(others.Append(candidate).Where(c => c.Type == CarouselType.Home)))
        {
            // 即使新版已下架或没有置顶，它的上线时间也会截断上一版的置顶。
            var published = row.PublishAt ?? DateTime.MinValue;
            var replaced = DateTime.MaxValue;
            if (row.GameEntryId is int game)
            {
                replaced = replacements.GetValueOrDefault(game, DateTime.MaxValue);
                replacements[game] = published;
            }
            if (row.Priority < 0 || row.PinStartAt is not DateTime start || row.PinEndAt is not DateTime end) continue;
            if (start < published) start = published;
            if (start < now) start = now;
            if (end > replaced) end = replaced;
            if (start >= end) continue;

            // 同一时刻的开始和结束合并计算，允许无缝交接。
            changes[start] = changes.GetValueOrDefault(start) + 1;
            changes[end] = changes.GetValueOrDefault(end) - 1;
        }

        var count = 0;
        foreach (var change in changes.Values)
        {
            count += change;
            if (count > PinCapacity) return "该时段的三个置顶位已满，请调整时间。";
        }
        return null;
    }
}
