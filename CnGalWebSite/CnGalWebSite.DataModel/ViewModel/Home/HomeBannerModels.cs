using System;
using System.Collections.Generic;

namespace CnGalWebSite.DataModel.ViewModel.Home;

public class HomeBannerEditModel
{
    public int Version { get; set; } = 1;
    public int GameEntryId { get; set; }
    public string Image { get; set; }
    public string AltText { get; set; }
    public string ExternalUrl { get; set; }
    public string EvidenceUrl { get; set; }
    public DateTime? PublishAt { get; set; }
    public string Note { get; set; }
}

public class BannerSchedule
{
    public const int DefaultPinDays = 14;

    public DateTime? PublishAt { get; set; }
    public DateTime? PinStartAt { get; set; }
    public DateTime? PinEndAt { get; set; }
}

public class BannerReview
{
    public HomeBannerEditModel Draft { get; set; }
    public BannerGame Game { get; set; }
    public string PublicationStatus { get; set; }
    public List<string> RecentSubmissions { get; set; } = new();
}

public class BannerGame
{
    public int Id { get; set; }
    public string Name { get; set; }
    public DateTime? ReleaseAt { get; set; }
    public string Cover { get; set; }
    public string BriefIntroduction { get; set; }
    public List<BannerRelease> Releases { get; set; } = new();
}

public class BannerRelease
{
    public string Name { get; set; }
    public DateTime? Date { get; set; }
    public string Link { get; set; }
}

public class PublishedBanner : CarouselViewModel
{
    public int? GameEntryId { get; set; }
    public string GameName { get; set; }
    public bool IsPinned { get; set; }
}

public class PublishedBanners
{
    public const int PoolLimit = 3;

    public int Total { get; set; }
    public int Pinned { get; set; }
    public int Pool => Total - Pinned;
    public double? Probability => Pool == 0 ? null : Math.Min(PoolLimit, Pool) / (double)Pool;
    public List<PublishedBanner> Items { get; set; } = new();
}
