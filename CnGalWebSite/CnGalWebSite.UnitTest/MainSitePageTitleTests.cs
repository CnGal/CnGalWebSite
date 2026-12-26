using System.Reflection;
using CnGalWebSite.MainSite.Shared;
using CnGalWebSite.MainSite.Shared.Pages.Admin;
using CnGalWebSite.MainSite.Shared.Pages.Entry;
using CnGalWebSite.MainSite.Shared.Pages.Lottery;
using CnGalWebSite.MainSite.Shared.Pages.Video;
using CnGalWebSite.MainSite.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class MainSitePageTitleTests
{
    [Test]
    public void PagesWithoutPrerenderingDeclareAnInitialTitle()
    {
        var pages = typeof(AssemblyMarker).Assembly.GetTypes()
            .Where(type => type.IsDefined(typeof(RouteAttribute))
                && type.GetCustomAttribute<RenderModeAttribute>()?.Mode is InteractiveServerRenderMode { Prerender: false })
            .ToArray();

        Assert.That(pages, Is.Not.Empty);
        foreach (var page in pages)
        {
            var route = new RouteData(page, new Dictionary<string, object?>());
            Assert.That(RouteTitleAttribute.Resolve(route), Is.Not.Null.And.Not.Empty, page.Name);
        }
    }

    [TestCase(typeof(AdminCircuitsPage), null, "线路版块")]
    [TestCase(typeof(AdminCommoditiesPage), null, "看板娘小卖铺")]
    [TestCase(typeof(AdminIndexPage), null, "管理后台")]
    [TestCase(typeof(DrawLotteryPage), null, "抽奖")]
    [TestCase(typeof(EntryEditPage), null, "创建词条")]
    [TestCase(typeof(EntryEditPage), 42, "编辑词条")]
    [TestCase(typeof(VideoEditPage), 0L, "发布视频")]
    [TestCase(typeof(VideoEditPage), 42L, "编辑视频")]
    public void InitialTitleMatchesOriginalPageTitle(Type page, object? id, string expected)
    {
        var route = new RouteData(page, new Dictionary<string, object?> { ["Id"] = id });
        Assert.That(RouteTitleAttribute.Resolve(route), Is.EqualTo(expected));
    }

    [TestCase("  测试  ", null, "  测试  ")]
    [TestCase("原标题", 503, "原标题")]
    [TestCase(" ", null, "文章详情")]
    [TestCase(null, 404, "文章不存在")]
    [TestCase(null, 403, "无权查看文章")]
    [TestCase(null, 503, "文章加载失败")]
    public void DetailTitleOnlyFallsBackWhenMissing(string? name, int? status, string expected)
    {
        Assert.That(PageTitles.Detail("文章", name, status), Is.EqualTo(expected));
    }
}
