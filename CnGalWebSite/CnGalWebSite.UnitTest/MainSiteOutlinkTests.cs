using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.MainSite.Shared.Components.Features.Article.Detail;
using CnGalWebSite.MainSite.Shared.Components.Features.Entry.Detail;
using CnGalWebSite.MainSite.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class MainSiteOutlinkTests
{
    [Test]
    public void DetailOutlinksUseLinkForNavigationAndDescriptionOnlyForDisplay()
    {
        var links = ExternalLinkHelper.GetOutlinks(
        [
            new() { Link = "//invalid.example.org", DisplayValue = "https://example.org/not-a-link" },
            new() { Link = " https://example.org/home ", DisplayName = "官网", DisplayValue = "作品介绍" },
            new() { Link = "https://example.org/info", DisplayValue = "介绍" },
            new() { Link = "/entries/index/1" }
        ]).ToArray();

        Assert.That(links.Select(item => (item.Href, item.Label)), Is.EqualTo(new[]
        {
            ("https://example.org/home", "官网"),
            ("https://example.org/info", "介绍"),
            ("/entries/index/1", "/entries/index/1")
        }));
        Assert.That(links[0].Description, Is.EqualTo("作品介绍"));
        Assert.That(links[1].Description, Is.Null);
    }

    [TestCase("")]
    [TestCase("简介")]
    [TestCase("//example.org")]
    [TestCase("javascript:void(0)")]
    public void InvalidArticleDestinationNeverFallsBackToDescription(string link)
    {
        var item = new RelevancesKeyValueModel { Link = link, DisplayValue = "https://example.org/text" };
        Assert.That(ExternalLinkHelper.GetOutlinks([item]), Is.Empty);
    }

    [TestCase("javascript:void(0)", false)]
    [TestCase(" https://example.org/post ", true)]
    public async Task AuthorCreditsRemainVisibleWhenTheSourceLinkIsInvalid(string link, bool showLink)
    {
        var html = await RenderAsync<ArticleAuthor>(new()
        {
            [nameof(ArticleAuthor.AuthorName)] = "Editor",
            [nameof(ArticleAuthor.OriginalAuthor)] = "OriginalAuthor",
            [nameof(ArticleAuthor.OriginalLink)] = link
        });
        Assert.That(html, Does.Contain("OriginalAuthor").And.Not.Contain("javascript:"));
        Assert.That(html.Contains("href=\"https://example.org/post\""), Is.EqualTo(showLink));
    }

    [Test]
    public async Task GameInheritsLinksOnlyOnceAndOnlyFromPublicPublishersAndProductionGroups()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        static Entry Group(int id) => new()
        {
            Id = id, Name = "group" + id, DisplayName = "group" + id, Type = EntryType.ProductionGroup,
            Outlinks = { new() { Name = "官网", Link = $"https://example.org/{id}" } }
        };
        static EntryStaff Staff(Entry entry, PositionGeneralType position) => new()
        {
            ToEntry = entry.Id, ToEntryNavigation = entry, PositionGeneral = position
        };

        var hidden = Group(1);
        hidden.IsHidden = true;
        var disabled = Group(2);
        disabled.IsHideOutlink = true;
        var publisher = Group(3);
        var game = new Entry
        {
            Name = "Game", Type = EntryType.Game,
            Outlinks = { new() { Name = "官网", Link = "https://example.org/game" } },
            EntryStaffFromEntryNavigation =
            {
                Staff(hidden, PositionGeneralType.ProductionGroup),
                Staff(disabled, PositionGeneralType.Publisher),
                Staff(publisher, PositionGeneralType.Publisher),
                Staff(publisher, PositionGeneralType.ProductionGroup),
                Staff(Group(4), PositionGeneralType.ProductionGroup),
                Staff(Group(5), PositionGeneralType.Other)
            }
        };
        var view = await new RealRecordServices(db).Get<EntryService>().GetEntryIndexViewModelAsync(game);
        Assert.That(view.OtherRelevances.Select(s => s.Link), Is.EquivalentTo(new[]
        {
            "https://example.org/game", "https://example.org/3", "https://example.org/4"
        }));
    }

    [TestCase(true, "123", true)]
    [TestCase(false, "123", false)]
    [TestCase(true, "javascript:void(0)", false)]
    [TestCase(true, "", false)]
    public async Task ReleaseCardsRetainDetailsAndOnlyShowAllowedLinks(bool showStoreLinks, string link, bool expectLink)
    {
        var release = new GameReleaseViewModel { Name = "ReleaseDetails", PublishPlatformType = PublishPlatformType.Steam, Link = link };
        var html = await RenderAsync<EntryReleaseCards>(new()
        {
            [nameof(EntryReleaseCards.Releases)] = new[] { release },
            [nameof(EntryReleaseCards.ShowStoreLinks)] = showStoreLinks
        });

        Assert.That(html, Does.Contain("ReleaseDetails"));
        if (expectLink)
        {
            Assert.That(html, Does.Contain("href=\"https://store.steampowered.com/app/123"));
        }
        else
        {
            Assert.That(html, Does.Not.Contain("href="));
        }
    }

    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters));
            return root.ToHtmlString();
        });
    }
}
