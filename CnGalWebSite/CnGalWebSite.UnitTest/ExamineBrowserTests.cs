using System.Net.Http.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace CnGalWebSite.UnitTest;

/// <summary>Opt-in tests against the real MainSite host and the local Fixtures/examine_api.py API.</summary>
[TestFixture, Explicit("Start the local fixture API on 5361 and MainSite on 5167; see Fixtures/Examine.md.")]
public class ExamineBrowserTests
{
    private IPlaywright _playwright = default!;
    private IBrowser _browser = default!;
    private IBrowserContext _context = default!;
    private IPage _page = default!;
    private readonly List<string> _errors = [];
    private const string Site = "http://127.0.0.1:5167";

    [SetUp]
    public async Task SetUp()
    {
        using var http = new HttpClient();
        var marker = await http.GetStringAsync("http://127.0.0.1:5361/__fixture");
        Assert.That(marker, Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("http://127.0.0.1:5361/__reset", new { });
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        _context = await _browser.NewContextAsync(new() { ViewportSize = new() { Width = 1440, Height = 1000 }, Locale = "zh-CN" });
        await _context.RouteAsync("**/*", route => new Uri(route.Request.Url).Host is "127.0.0.1" or "localhost" ? route.ContinueAsync() : route.AbortAsync());
        await _context.AddCookiesAsync([new() { Name = "cg-ai-guide", Value = "dismissed", Url = Site }]);
        _page = await _context.NewPageAsync();
        _errors.Clear();
        _page.PageError += (_, error) => _errors.Add(error);
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_page is not null && TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
        {
            TestContext.Progress.WriteLine($"Browser URL: {_page.Url}");
            TestContext.Progress.WriteLine(await _page.Locator("body").InnerTextAsync());
            await _page.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), "failure.png"), FullPage = true });
        }
        if (_browser is not null) await _browser.DisposeAsync();
        _playwright?.Dispose();
        Assert.That(_errors, Is.Empty, "Browser JavaScript errors");
    }

    [Test]
    public async Task DefaultAiModeRestoresSharedCachingWithoutReopeningGuide()
    {
        await _page.SetViewportSizeAsync(375, 850);
        await _context.ClearCookiesAsync();
        await _context.AddCookiesAsync([new() { Name = "cg-ai-content", Value = "v1:mask", Url = Site }]);
        await _page.GotoAsync(Site + "/entries/index/42");
        var root = _page.Locator("html");
        await Expect(root).ToHaveAttributeAsync("data-cookie-theme", "cg-theme");
        await Expect(root).ToHaveAttributeAsync("data-cookie-mini-mode", "cg-mini-mode");
        await Expect(root).ToHaveAttributeAsync("data-cookie-ai-content", "cg-ai-content");
        await Expect(root).ToHaveAttributeAsync("data-cookie-ai-guide", "cg-ai-guide");
        await Expect(root).ToHaveAttributeAsync("data-ai-guide", "hidden");
        Assert.That((await _context.CookiesAsync()).Any(c => c.Name == "cg-ai-content"), Is.False);

        foreach (var mode in new[] { "hide", "none", "only", "mask" })
        {
            await _page.Locator("[data-cg-action='ai-menu-toggle']:visible").ClickAsync();
            var response = await _page.RunAndWaitForResponseAsync(
                () => _page.Locator($"[data-cg-action='ai-content-save'][data-ai-mode='{mode}']:visible").ClickAsync(),
                r => r.Request.IsNavigationRequest && r.Url == Site + "/entries/index/42");
            await Expect(root).ToHaveAttributeAsync("data-ai-mode", mode);
            await Expect(root).ToHaveAttributeAsync("data-ai-guide", "hidden");
            var cookies = (await _context.CookiesAsync()).ToDictionary(c => c.Name, c => c.Value);
            Assert.That(cookies["cg-ai-guide"], Is.EqualTo("dismissed"));
            Assert.That(cookies.GetValueOrDefault("cg-ai-content"), Is.EqualTo(mode == "mask" ? null : $"v1:{mode}"));
            Assert.That(response.Headers["cache-control"], Does.Contain(mode == "mask" ? "s-maxage=1800" : "private, no-store"));
        }
    }

    [Test]
    public async Task ProfileEditRecordsPreserveFiltersSortingAndHistory()
    {
        await _page.SetViewportSizeAsync(375, 850);
        await _page.GotoAsync(Site + "/space/index/editor-test?tab=editrecords&editRecordsPage=2");
        var list = _page.GetByRole(AriaRole.List, new() { Name = "编辑记录" });
        var cards = list.GetByRole(AriaRole.Listitem);
        await Expect(list.GetByRole(AriaRole.Link, new() { Name = "词条编辑 4", Exact = true })).ToBeVisibleAsync();
        await Expect(cards).ToHaveCountAsync(4);
        await Expect(cards.First.GetByText("已通过", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(cards.First.GetByText("词条", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Table)).ToHaveCountAsync(0);
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "第 2 页" })).ToHaveAttributeAsync("aria-current", "page");
        await _page.GetByRole(AriaRole.Button, new() { Name = "上一页" }).ClickAsync();
        await Expect(cards.First).ToContainTextAsync("词条编辑 14");
        var filters = _page.GetByRole(AriaRole.Group, new() { Name = "审核状态筛选" });
        var passedFilter = filters.GetByRole(AriaRole.Button, new() { Name = "已通过", Exact = true });
        await passedFilter.ClickAsync();
        await Expect(cards).ToHaveCountAsync(5);
        var objectLink = list.GetByRole(AriaRole.Link, new() { Name = "词条编辑 13", Exact = true });
        await Expect(objectLink).ToHaveAttributeAsync("href", "/entries/index/42");
        await objectLink.ClickAsync(new() { Trial = true });
        await Expect(list.GetByRole(AriaRole.Link, new() { Name = "查看编辑记录 #13 · 编辑词条主要信息" }))
            .ToHaveAttributeAsync("href", "/home/editrecord?ContrastId=13&Mode=record");
        await Expect(list.GetByRole(AriaRole.Link, new() { Name = "夏日回响", Exact = true }))
            .ToHaveAttributeAsync("href", "/entries/index/42");
        await Expect(list.GetByRole(AriaRole.Link, new() { Name = "查看编辑记录 #10 · 编辑游玩记录" }))
            .ToHaveAttributeAsync("href", "/examine?Id=10");
        await Expect(list.GetByText("待审核", new() { Exact = true })).ToHaveCountAsync(0);
        await _page.GetByRole(AriaRole.Combobox, new() { Name = "编辑记录排序" }).ClickAsync();
        await _page.GetByRole(AriaRole.Option, new() { Name = "处理时间升序", Exact = true }).ClickAsync();
        await Expect(cards.First.GetByRole(AriaRole.Link, new() { Name = "词条编辑 1", Exact = true })).ToBeVisibleAsync();
        await _page.ReloadAsync();
        await Expect(cards.First.GetByRole(AriaRole.Link, new() { Name = "词条编辑 1", Exact = true })).ToBeVisibleAsync();
        await Expect(passedFilter).ToHaveAttributeAsync("aria-pressed", "true");
        await NoOverflow();

        await filters.GetByRole(AriaRole.Button, new() { Name = "待审核", Exact = true }).ClickAsync();
        await Expect(list.GetByRole(AriaRole.Link, new() { Name = "查看编辑记录 #12 · 编辑词条主要信息" }))
            .ToHaveAttributeAsync("href", "/examine?Id=12");
        await _page.GoBackAsync();
        await Expect(passedFilter).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(cards.First.GetByRole(AriaRole.Link, new() { Name = "词条编辑 1", Exact = true })).ToBeVisibleAsync();

        await filters.GetByRole(AriaRole.Button, new() { Name = "未通过", Exact = true }).ClickAsync();
        var rejectedLink = _page.GetByRole(AriaRole.Link, new() { Name = "查看编辑记录 #2 · 编辑词条主要信息" });
        var rejectedCard = cards.Filter(new() { Has = rejectedLink });
        await Expect(rejectedCard.GetByText("未通过", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(rejectedLink).ToHaveAttributeAsync("href", "/examine?Id=2");
        await rejectedLink.ClickAsync();
        await Expect(_page).ToHaveURLAsync(Site + "/examine?Id=2");
        await Expect(_page).ToHaveTitleAsync("审核详情 - CnGal 中文GalGame资料站");
    }

    [Test]
    public async Task ResponsiveThemesAndRecordNavigation()
    {
        var output = OutputDirectory();
        foreach (var theme in new[] { "light", "dark" })
        {
            await _context.AddCookiesAsync([new() { Name = "cg-theme", Value = theme, Url = Site }]);
            foreach (var width in new[] { 360, 375, 768, 1024, 1440 })
            {
                await _page.SetViewportSizeAsync(width, 1000);
                await _page.GotoAsync(Site + "/home/editrecord?ContrastId=20");
                await Expect(_page.Locator(".edit-record-detail")).ToBeVisibleAsync();
                await Expect(_page.Locator(".record-object h2")).ToHaveTextAsync("夏日回响 · 特别篇");
                var timeline = _page.Locator(".edit-record-timeline");
                if (width >= 1024) await Expect(timeline).ToBeVisibleAsync();
                else
                {
                    await Expect(timeline).ToBeHiddenAsync();
                    await _page.Locator(".edit-record-page__records-toggle").ClickAsync();
                    await Expect(timeline).ToBeVisibleAsync();
                    await _page.Locator(".edit-record-page__records-toggle").ClickAsync();
                }
                await Expect(_page.Locator(".record-comparison__row").First).ToBeVisibleAsync();
                await NoOverflow();
                await _page.ScreenshotAsync(new() { Path = Path.Combine(output, $"record-{theme}-{width}.png"), FullPage = true });
                await _page.GetByRole(AriaRole.Link, new() { Name = "历史版本对比", Exact = true }).ClickAsync();
                await Expect(_page.Locator(".record-selector")).ToBeVisibleAsync();
                await Expect(_page.Locator(".edit-record-page__comparison-heading h2")).ToHaveTextAsync("版本 #20 → #30");
                await NoOverflow();
                await _page.ScreenshotAsync(new() { Path = Path.Combine(output, $"compare-{theme}-{width}.png"), FullPage = true });
                await _page.GotoAsync(Site + "/examine?Id=101");
                await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true })).ToBeEnabledAsync();
                await NoOverflow();
                await _page.ScreenshotAsync(new() { Path = Path.Combine(output, $"review-{theme}-{width}.png"), FullPage = true });
                await _page.GotoAsync(Site + "/examine?Id=102");
                var history = _page.GetByRole(AriaRole.Link, new() { Name = "查看编辑记录", Exact = true });
                await Expect(_page.Locator(".record-object").GetByRole(AriaRole.Link, new() { Name = "查看编辑记录", Exact = true })).ToBeVisibleAsync();
                await Expect(history).ToHaveCountAsync(1);
                await Expect(_page.Locator(".record-comparison__row").First).ToBeVisibleAsync();
                await Expect(history).ToHaveAttributeAsync("href", "/home/editrecord?ContrastId=102&Mode=record");
                await NoOverflow();
                await _page.ScreenshotAsync(new() { Path = Path.Combine(output, $"review-approved-{theme}-{width}.png"), FullPage = true });
                await history.ClickAsync();
                await Expect(_page.Locator(".edit-record-page__notice")).ToHaveCountAsync(0);
                await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #102");
            }
        }
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=20");
        await Expect(_page.Locator(".edit-record-detail")).ToBeVisibleAsync();
        await _page.Locator("[data-toggle-all]").ClickAsync();
        await Expect(_page.Locator("[data-diff-group][open]")).ToHaveCountAsync(0);
        await _page.Locator(".edit-record-timeline__item").First.ClickAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #30");
        await Expect(_page.Locator("[data-diff-group][open]").First).ToBeVisibleAsync();
        await _page.GoBackAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #20");
        await _page.GoForwardAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #30");
        await _page.ReloadAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #30");
    }

    [Test]
    public async Task ComparisonSelectionSameVersionAndInvalidParameters()
    {
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=20&CurrentId=0");
        await Expect(_page.Locator(".edit-record-page__comparison-heading h2")).ToHaveTextAsync("版本 #20 → #30");
        var baseline = _page.GetByRole(AriaRole.Combobox, new() { Name = "基准版本", Exact = true });
        await baseline.FocusAsync();
        await baseline.PressAsync("Enter");
        await Expect(baseline).ToHaveAttributeAsync("aria-expanded", "true");
        await baseline.PressAsync("Escape");
        await Expect(baseline).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(baseline).ToBeFocusedAsync();
        var selectors = _page.Locator(".record-selector .cg-select__trigger");
        await selectors.Nth(1).ClickAsync();
        await _page.Locator(".cg-select__option").Filter(new() { HasText = "#20 ·" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "对比版本", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".edit-record-page__notice")).ToHaveTextAsync("两个版本相同。");
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=30&CurrentId=20");
        await Expect(_page.Locator(".edit-record-page__notice")).ToContainTextAsync("基准版本不能晚于目标版本");
        await Expect(_page.Locator(".edit-record-timeline")).ToBeVisibleAsync();
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=20&CurrentId=999");
        await Expect(_page.Locator(".edit-record-page__notice")).ToContainTextAsync("同一对象");
        await _page.GotoAsync(Site + "/home/editrecord");
        await Expect(_page.Locator(".edit-record-page__state")).ToContainTextAsync("有效的编辑记录 ID");
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=not-a-number");
        await Expect(_page.Locator(".edit-record-page__state")).ToContainTextAsync("有效的编辑记录 ID");
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=900");
        await Expect(_page.Locator(".edit-record-page__state")).ToHaveTextAsync("此对象暂无已通过的编辑记录。");
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=901");
        await Expect(_page.Locator(".edit-record-detail")).ToBeVisibleAsync();
        await _page.GetByRole(AriaRole.Link, new() { Name = "历史版本对比", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".edit-record-page__notice")).ToHaveTextAsync("两个版本相同。");
    }

    [Test]
    public async Task ExamineDetailReportsInvalidIdOnBothRoutes()
    {
        foreach (var path in new[] { "/examine?Id=not-a-number", "/home/examines" })
        {
            await _page.GotoAsync(Site + path);
            await Expect(_page.Locator(".examine-detail-page__error")).ToContainTextAsync("有效的审核记录 ID");
        }
    }

    [TestCase(375)]
    [TestCase(1440)]
    public async Task FirstUploadShowsOnlyTheNewPicturesAtTheirOwnAspectRatio(int width)
    {
        await _page.SetViewportSizeAsync(width, 950);
        await _page.GotoAsync(Site + "/examine?Id=916");
        var group = _page.Locator("[data-diff-group]").Filter(new() { HasText = "缩略图" });
        await Expect(group.Locator("[data-kind=added]")).ToHaveCountAsync(3);
        await Expect(group.Locator("[data-headings], .row-pair, img[src*='/images/default/']")).ToHaveCountAsync(0);
        await Expect(group).Not.ToContainTextAsync("文件地址");
        await Expect(group).Not.ToContainTextAsync("优先级");
        var pictures = group.Locator(".record-value__picture");
        await Expect(pictures).ToHaveCountAsync(3);
        foreach (var picture in await pictures.AllAsync())
        {
            await picture.ScrollIntoViewIfNeededAsync();
            var img = picture.Locator(".record-image img");
            await img.EvaluateAsync("img => img.decode()");
            await Expect(img).ToBeVisibleAsync();
            var size = await img.EvaluateAsync<int[]>("img => [img.naturalWidth, img.naturalHeight]");
            await Expect(picture.Locator("figcaption")).ToHaveTextAsync($"{size[0]} × {size[1]} 像素");
            var frame = (await picture.Locator(".cg-image-gallery__preview-slide").BoundingBoxAsync())!;
            var preview = (await img.BoundingBoxAsync())!;
            var zoom = (await picture.GetByRole(AriaRole.Button, new() { Name = "全屏查看" }).BoundingBoxAsync())!;
            Assert.Multiple(() =>
            {
                Assert.That(zoom.Y, Is.GreaterThanOrEqualTo(frame.Y + frame.Height));
                Assert.That(frame.Width, Is.EqualTo(preview.Width + 2).Within(1));
                Assert.That(frame.Height, Is.EqualTo(preview.Height + 2).Within(1));
                Assert.That(preview.Width, Is.EqualTo(preview.Height * size[0] / size[1]).Within(1));
                Assert.That(preview.Width, Is.LessThanOrEqualTo(size[0]));
                Assert.That(preview.Height, Is.LessThanOrEqualTo(300));
                if (size[0] == 96) Assert.That(preview.Width, Is.EqualTo(96));
            });
        }
        await NoOverflow();
        var open = pictures.First.GetByRole(AriaRole.Button, new() { Name = "全屏查看" });
        var viewer = pictures.First.Locator("dialog");
        await open.ClickAsync();
        await Expect(viewer).ToBeVisibleAsync();
        await viewer.Locator("[data-cg-image-gallery-fs-image]").ClickAsync();
        await Expect(viewer).ToBeVisibleAsync();
        await viewer.Locator(".cg-image-gallery__fullscreen-image-wrap").ClickAsync(new() { Position = new() { X = 4, Y = 4 } });
        await Expect(viewer).ToBeHiddenAsync();
        await Expect(open).ToBeFocusedAsync();
        await open.ClickAsync();
        await Expect(viewer).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(viewer).ToBeHiddenAsync();
    }

    [Test]
    public async Task PendingDependencyPermissionsAndFailedImages()
    {
        await _page.GotoAsync(Site + "/examine?Id=104");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true })).ToBeDisabledAsync();
        var dependency = _page.Locator(".record-meta").GetByRole(AriaRole.Link, new() { Name = "查看前置审核 #101", Exact = true });
        await Expect(dependency).ToBeVisibleAsync();
        await Expect(dependency).ToHaveAttributeAsync("href", "/examine?Id=101");
        await _page.GotoAsync(Site + "/examine?Id=105");
        await Expect(_page.Locator(".examine-detail-panel")).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true })).ToHaveCountAsync(0);
        await _page.GotoAsync(Site + "/examine?Id=106");
        await Expect(_page.GetByText("这是一条单份评论内容。", new() { Exact = true })).ToHaveCountAsync(1);
        await _page.GotoAsync(Site + "/examine?Id=110");
        await Expect(_page.Locator(".record-object .record-image__fallback")).ToBeVisibleAsync();
        await _page.Locator(".record-comparison").ScrollIntoViewIfNeededAsync();
        await Expect(_page.Locator(".record-comparison .record-image__fallback")).ToBeVisibleAsync();
        await Expect(_page.Locator(".record-value__picture figcaption")).ToBeEmptyAsync();
        await _page.GotoAsync(Site + "/examine?Id=111");
        await Expect(_page.Locator(".record-notes__empty")).ToHaveCountAsync(1);
        await Expect(_page.Locator(".record-comparison__empty")).ToBeVisibleAsync();
        await _page.GotoAsync(Site + "/examine?Id=102");
        await Expect(_page.GetByRole(AriaRole.Tab, new() { Name = "原始数据", Exact = true })).ToBeVisibleAsync();
        await Expect(_page.Locator(".record-notes")).ToContainTextAsync("资料已核对。");
        await Expect(_page.Locator(".record-notes")).Not.ToContainTextAsync("原始数据");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task TextChangesHighlightRemovedAndAddedContent()
    {
        await _page.GotoAsync(Site + "/examine?Id=101");

        await Expect(_page.Locator(".record-diff-text__change--removed").First).ToBeVisibleAsync();
        await Expect(_page.Locator(".record-diff-text__change--added").First).ToBeVisibleAsync();
        await Expect(_page.Locator(".record-value__body-diff--before del").First).ToBeVisibleAsync();
        await Expect(_page.Locator(".record-value__body-diff--after ins").First).ToBeVisibleAsync();
    }

    [TestCase("light", 375)]
    [TestCase("dark", 375)]
    [TestCase("light", 1440)]
    [TestCase("dark", 1440)]
    [TestCase("light", 360)]
    [TestCase("dark", 360)]
    [TestCase("light", 768)]
    [TestCase("dark", 768)]
    [TestCase("light", 1024)]
    [TestCase("dark", 1024)]
    public async Task RawDataKeepsDiffStyles(string theme, int width)
    {
        await _context.AddCookiesAsync([new() { Name = "cg-theme", Value = theme, Url = Site }]);
        await _page.SetViewportSizeAsync(width, 1000);
        var sourceMediaRequests = new List<string>();
        _page.Request += (_, request) => { if (request.Url.Contains("?raw-")) sourceMediaRequests.Add(request.Url); };
        await _page.GotoAsync(Site + "/home/editrecord?ContrastId=20");
        await _page.GetByRole(AriaRole.Tab, new() { Name = "原始数据", Exact = true }).ClickAsync();
        var raw = _page.Locator(".review-content__description");
        await Expect(raw).ToContainTextAsync("补充游戏简介与关联资料，更新主视觉。");
        await Expect(raw).ToContainTextAsync("# Markdown 标题 **加粗** [链接](https://example.com/)");
        await Expect(raw).ToContainTextAsync("<img src=");
        await Expect(raw).ToContainTextAsync("<del>作者原有删除线</del><ins class='diffmod'>作者原有下划线</ins> &amp;");
        await Expect(raw).ToContainTextAsync("</iframe><br>");
        await Expect(raw.Locator("img, iframe, a, h1, strong, .cg-html-content")).ToHaveCountAsync(0);
        Assert.That(sourceMediaRequests, Is.Empty, "Raw source must not initiate media requests.");
        foreach (var (tag, token, decoration) in new[]
                 { ("del", "--cg-color-error", "line-through"), ("ins", "--cg-color-success", "none") })
        {
            var change = raw.Locator(tag);
            await Expect(change).ToBeVisibleAsync();
            Assert.That(await change.EvaluateAsync<bool>("""
                (el, args) => {
                    const style = getComputedStyle(el);
                    const probe = document.createElement('span');
                    probe.style.color = `var(${args.token})`;
                    el.append(probe);
                    const expected = getComputedStyle(probe).color;
                    probe.remove();
                    return style.color === expected && style.textDecorationLine === args.decoration
                        && style.backgroundColor !== 'rgba(0, 0, 0, 0)';
                }
                """, new { token, decoration }), Is.True, $"{theme}: {tag} styles");
        }
        await NoOverflow();
        await _page.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), $"raw-diff-{theme}-{width}.png"), FullPage = true });
    }

    [TestCase("light", 375)]
    [TestCase("dark", 375)]
    [TestCase("light", 1440)]
    [TestCase("dark", 1440)]
    public async Task BodyImageCaptionsAreMutedAndKeepLinks(string theme, int width)
    {
        await _context.AddCookiesAsync([new() { Name = "cg-theme", Value = theme, Url = Site }]);
        await _page.SetViewportSizeAsync(width, 1000);
        await _page.GotoAsync(Site + "/entries/index/42");
        await Expect(_page).ToHaveTitleAsync("图片注释测试 - CnGal 中文GalGame资料站");
        await Expect(_page.Locator("#caption-plain")).ToBeVisibleAsync();
        foreach (var id in new[] { "plain", "linked", "outside", "semantic", "long", "next" })
        {
            Assert.That(await _page.Locator("#caption-" + id).EvaluateAsync<bool>("""
                el => {
                    const style = getComputedStyle(el);
                    const ordinary = getComputedStyle(document.querySelector('#ordinary-bold'));
                    return style.display === 'block' && style.textAlign === 'center'
                        && style.fontWeight === '400' && parseFloat(style.fontSize) < parseFloat(ordinary.fontSize)
                        && style.color === getComputedStyle(document.querySelector('#caption-plain')).color
                        && el.scrollWidth <= el.clientWidth + 1;
                }
                """), Is.True, $"{theme}: {id} caption");
        }
        Assert.That(await _page.Locator("#ordinary-bold").EvaluateAsync<string>("el => getComputedStyle(el).fontWeight"), Is.EqualTo("700"));
        Assert.That(await _page.Locator("#ordinary-link").EvaluateAsync<string>("el => getComputedStyle(el).color"),
            Is.Not.EqualTo(await _page.Locator("#caption-plain").EvaluateAsync<string>("el => getComputedStyle(el).color")));
        var link = _page.Locator("#caption-link");
        await Expect(link).ToHaveAttributeAsync("href", "https://example.com/game");
        await link.HoverAsync();
        Assert.That(await _page.Locator("#caption-linked").EvaluateAsync<string>("el => getComputedStyle(el).textDecorationLine"), Is.EqualTo("underline"));
        await link.FocusAsync();
        Assert.That(await link.EvaluateAsync<string>("el => getComputedStyle(el).outlineStyle"), Is.EqualTo("solid"));
        await Expect(_page.Locator("#caption-semantic a")).ToHaveAttributeAsync("href", "https://example.com/source");
        await NoOverflow();
        await _page.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), $"body-captions-{theme}-{width}.png"), FullPage = true });
    }

    [Test]
    public async Task RecordNavigationNeverFlashesInvalidId()
    {
        // Persist evidence across enhanced navigation, history restores and reloads.
        await _context.AddInitScriptAsync("""
            const invalidMessage = '请提供有效的编辑记录 ID。';
            const inspect = node => {
                if (node.textContent?.includes(invalidMessage)) sessionStorage.setItem('invalid-record-flash', 'true');
            };
            new MutationObserver(changes => {
                for (const change of changes) {
                    if (change.type === 'characterData') inspect(change.target);
                    for (const node of change.addedNodes) inspect(node);
                }
            }).observe(document, { subtree: true, childList: true, characterData: true });
            """);
        await _page.GotoAsync(Site + "/entries/index/42");
        await _page.Locator(".edit-record-list-card__item").ClickAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #20");
        await _page.GetByRole(AriaRole.Link, new() { Name = "历史版本对比", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".edit-record-page__comparison-heading h2")).ToHaveTextAsync("版本 #20 → #30");
        await _page.GetByRole(AriaRole.Link, new() { Name = "该次修改", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".review-content")).ToBeVisibleAsync();
        await _page.Locator(".edit-record-timeline__item").First.ClickAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #30");
        await _page.GoBackAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #20");
        await _page.GoForwardAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #30");
        await _page.ReloadAsync();
        await Expect(_page.Locator(".review-content")).ToBeVisibleAsync();
        // The fixture deliberately delays record 19, allowing a switch while it is loading.
        await _page.Locator(".edit-record-timeline__item[href*='ContrastId=19&']").ClickAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #19");
        await _page.Locator(".edit-record-timeline__item").First.ClickAsync();
        await Expect(_page.Locator(".record-meta__id")).ToHaveTextAsync("记录 #30");
        await Expect(_page.Locator(".review-content")).ToBeVisibleAsync();
        await _page.Locator(".record-object__action").ClickAsync();
        await Expect(_page.Locator("#caption-plain")).ToBeVisibleAsync();
        Assert.That(await _page.EvaluateAsync<string?>("sessionStorage.getItem('invalid-record-flash')"), Is.Null,
            "Leaving the edit-record route must not briefly validate its now-missing query parameters.");
        await _page.GoBackAsync();
        await Expect(_page.Locator(".review-content")).ToBeVisibleAsync();
        Assert.That(await _page.EvaluateAsync<string?>("sessionStorage.getItem('invalid-record-flash')"), Is.Null);
    }

    [Test]
    public async Task SubmissionFailureRetainsCommentsAndSuccessReturnsToContentCenter()
    {
        await _context.AddInitScriptAsync("""
            const inspect = node => {
                if (node.textContent?.includes('请提供有效的审核记录 ID')) {
                    sessionStorage.setItem('invalid-examine-flash', 'true');
                }
            };
            new MutationObserver(changes => {
                for (const change of changes) {
                    if (change.type === 'characterData') inspect(change.target);
                    for (const node of change.addedNodes) inspect(node);
                }
            }).observe(document, { subtree: true, childList: true, characterData: true });
            """);
        await _page.GotoAsync(Site + "/examine?Id=107");
        var comments = _page.GetByLabel("批注", new() { Exact = true });
        await comments.FillAsync("审核说明：已核对来源");
        await comments.BlurAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".examine-detail-panel__error")).ToContainTextAsync("模拟网络失败");
        await Expect(comments).ToHaveValueAsync("审核说明：已核对来源");
        await _page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true }).ClickAsync();
        await Expect(_page).ToHaveURLAsync(Site + "/usercenter");
        await Expect(_page.Locator(".user-center-page")).ToBeVisibleAsync();
        Assert.That(await _page.EvaluateAsync<string?>("sessionStorage.getItem('invalid-examine-flash')"), Is.Null,
            "The invalid-ID message must not render while returning to the content center.");
        await _page.GotoAsync(Site + "/examine?Id=108");
        await _page.GetByRole(AriaRole.Button, new() { Name = "驳回", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".examine-detail-panel__error")).ToContainTextAsync("此记录已被处理");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "通过", Exact = true })).ToHaveCountAsync(0);
    }

    [TestCase(375)]
    [TestCase(1440)]
    public async Task ModalPreservesPageScrollWhenOpenedAndClosed(int width)
    {
        await _page.SetViewportSizeAsync(width, 600);
        await _page.RunAndWaitForWebSocketAsync(() => _page.GotoAsync(Site + "/expo/lottery"),
            new() { Predicate = socket => new Uri(socket.Url).AbsolutePath == "/_blazor" });
        var trigger = _page.GetByText("抽奖规则", new() { Exact = true });
        await trigger.ClickAsync(new() { Trial = true });
        await trigger.EvaluateAsync("button => button.scrollIntoView({ block: 'center', behavior: 'instant' })");
        var scrollY = await _page.EvaluateAsync<double>("window.scrollY");
        Assert.That(scrollY, Is.GreaterThan(0));

        await trigger.ClickAsync();
        var rules = _page.Locator(".cg-rules-dialog");
        await Expect(rules).ToBeVisibleAsync();
        Assert.That(await _page.EvaluateAsync<double>("window.scrollY"), Is.EqualTo(scrollY));

        await _page.Keyboard.PressAsync("Escape");
        await Expect(rules).ToBeHiddenAsync();
        Assert.That(await _page.EvaluateAsync<double>("window.scrollY"), Is.EqualTo(scrollY));
    }

    [Test]
    public async Task ModalKeepsItsContentAndHeightUntilFadeOutFinishes()
    {
        await _page.RunAndWaitForWebSocketAsync(() => _page.GotoAsync(Site + "/expo/lottery"),
            new() { Predicate = socket => new Uri(socket.Url).AbsolutePath == "/_blazor" });
        var modal = _page.Locator(".cg-modal-panel").Filter(new() { Has = _page.Locator(".cg-rules-dialog") });
        foreach (var closeMethod in new[] { "button", "Escape", "backdrop" })
        {
            await _page.GetByText("抽奖规则", new() { Exact = true }).ClickAsync();
            await Expect(modal).ToBeVisibleAsync();
            await modal.EvaluateAsync("""
                async element => {
                    await Promise.allSettled(element.getAnimations().map(animation => animation.finished));
                    const height = element.offsetHeight;
                    element.exitFrames = new Promise(resolve => {
                        let sampled = false, collapsed = false;
                        function sample() {
                            const { display, opacity, flexDirection } = getComputedStyle(element);
                            if (display === 'none') {
                                resolve(sampled && !collapsed);
                                return;
                            }
                            if (Number(opacity) > 0 && Number(opacity) < 1) {
                                sampled = true;
                                collapsed ||= element.offsetHeight !== height || flexDirection !== 'column'
                                    || !element.querySelector('.cg-rules-dialog');
                            }
                            requestAnimationFrame(sample);
                        }
                        requestAnimationFrame(sample);
                    });
                }
                """);
            var element = (await modal.ElementHandleAsync())!;
            switch (closeMethod)
            {
                case "button": await modal.GetByRole(AriaRole.Button, new() { Name = "关闭" }).ClickAsync(); break;
                case "Escape": await _page.Keyboard.PressAsync("Escape"); break;
                case "backdrop": await _page.Mouse.ClickAsync(8, 8); break;
            }
            await Expect(_page.Locator(".cg-rules-dialog")).ToHaveCountAsync(0);
            Assert.That(await element.EvaluateAsync<bool>("element => element.exitFrames"), Is.True, closeMethod);
        }
    }

    [TestCase(360, "dark")]
    [TestCase(1440, "light")]
    public async Task AddedTagsShareOneNavigationStopAndKeepTheirLinksAndCounts(int width, string theme)
    {
        await _context.AddCookiesAsync([new() { Name = "cg-theme", Value = theme, Url = Site }]);
        await _page.SetViewportSizeAsync(width, 950);
        await _page.GotoAsync(Site + "/examine?Id=917");
        var root = _page.Locator(".record-comparison");
        var added = root.Locator("[data-kind=added]");
        var count = root.Locator("[data-group-count]");
        await Expect(root.Locator("[data-filter=added]")).ToHaveTextAsync("新增 7 项");
        await Expect(count).ToHaveTextAsync("7 项");
        await Expect(added).ToHaveCountAsync(1);
        await Expect(added.Locator("header strong")).ToHaveTextAsync("标签");
        var tags = added.GetByRole(AriaRole.Link);
        await Expect(tags).ToHaveCountAsync(7);
        await Expect(tags.First).ToHaveTextAsync("视觉小说（VNG）");
        await Expect(tags.Last).ToHaveTextAsync("红颜知己");
        for (var i = 0; i < 7; i++)
            await Expect(tags.Nth(i)).ToHaveAttributeAsync("href", $"/tags/index/{i + 1}");
        await Expect(root.Locator("output")).ToHaveTextAsync("1 处");
        await NoOverflow();
        Assert.That(await tags.EvaluateAllAsync<bool>("""
            links => {
                const dock = document.querySelector('.floating-action-toolbar').getBoundingClientRect();
                return links.every(link => link.getBoundingClientRect().right <= dock.left);
            }
            """), Is.True, "The floating toolbar should never cover a tag link");
        await root.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), $"added-tags-{width}.png") });

        await _page.GotoAsync(Site + "/examine?Id=116");
        await Expect(root.Locator("[data-filter='']")).ToContainTextAsync("全部 8");
        await Expect(count).ToHaveTextAsync("8 项");
        await Expect(root.Locator("output")).ToHaveTextAsync("2 处");
        await root.Locator("[data-filter=added]").ClickAsync();
        await Expect(count).ToHaveTextAsync("7 项");
        await Expect(root.Locator("output")).ToHaveTextAsync("1 处");
        await root.Locator("[data-step='1']").ClickAsync();
        await Expect(added).ToHaveAttributeAsync("data-diff-current", "");
        await Expect(root.Locator("[data-step='1']")).ToBeDisabledAsync();
        await root.Locator("[data-filter=removed]").ClickAsync();
        await Expect(count).ToHaveTextAsync("1 项");
        await Expect(added).ToBeHiddenAsync();
        await Expect(root.Locator("[data-kind=removed]")).ToContainTextAsync("旧标签");
        await root.Locator("[data-filter='']").ClickAsync();
        await Expect(count).ToHaveTextAsync("8 项");
        await NoOverflow();
    }

    [TestCase(360)]
    [TestCase(1440)]
    public async Task ComparisonToolsPreserveContext(int width)
    {
        await _page.SetViewportSizeAsync(width, 950);
        await _page.AddInitScriptAsync("""
            Object.defineProperty(navigator, 'clipboard', { value: { writeText: async text => window.copied = text } });
            """);
        await _page.GotoAsync(Site + "/examine?Id=112");
        var root = _page.Locator(".record-comparison");
        await Expect(root.Locator("[data-filter=added]")).ToContainTextAsync("2");
        await Expect(root.Locator("[data-filter=removed]")).ToContainTextAsync("1");
        await Expect(root.Locator(".row-inline")).ToHaveCountAsync(1);
        Assert.That(await root.Locator(".row-inline").IsVisibleAsync(), Is.EqualTo(width < 640));
        if (width < 640)
        {
            Assert.That(await root.Locator(".diff-bar").EvaluateAsync<bool>("""
                bar => {
                    const counts = bar.querySelector('.diff-bar__counts');
                    const chip = counts?.querySelector('button');
                    const groups = bar.querySelector('.diff-bar__groups');
                    if (!counts || !chip || !groups) return false;
                    const countsRect = counts.getBoundingClientRect();
                    const chipRect = chip.getBoundingClientRect();
                    const groupsRect = groups.getBoundingClientRect();
                    return countsRect.bottom - chipRect.bottom >= 6 && groupsRect.top - countsRect.bottom >= 6;
                }
                """), Is.True, "Mobile diff toolbar divider should have vertical spacing above and below");
        }
        await NoOverflow();
        await _page.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), $"mixed-{width}.png"), FullPage = true });
        await root.Locator("[data-filter=removed]").ClickAsync();
        await Expect(root.Locator("[data-diff-row]:visible")).ToHaveCountAsync(1);
        await root.Locator("[data-filter='']").ClickAsync();
        await root.Locator("[data-toggle-all]").ClickAsync();
        await Expect(root.Locator("[data-diff-group][open]")).ToHaveCountAsync(0);
        await root.Locator("[data-step='1']").ClickAsync();
        await Expect(root.Locator("[data-diff-group][open]")).ToHaveCountAsync(1);
        await Expect(root.Locator("[data-diff-current]").First).ToBeInViewportAsync();
        await _page.WaitForFunctionAsync("""
            () => {
                const bar = document.querySelector('.diff-bar').getBoundingClientRect();
                const mark = document.querySelector('[data-diff-current]').getBoundingClientRect();
                return bar.top > 60 && bar.top < 80 && mark.top >= bar.bottom && mark.top < bar.bottom + 25;
            }
            """, null, new() { Timeout = 3000 });
        await root.Locator("[data-step='1']").ClickAsync();
        await Expect(root.Locator("output")).ToContainTextAsync("2 /");
        await root.Locator("[data-step='-1']").ClickAsync();
        await Expect(root.Locator("output")).ToContainTextAsync("1 /");
        var groupSelect = root.GetByRole(AriaRole.Combobox, new() { Name = "跳转到分组", Exact = true });
        await Expect(groupSelect).ToHaveTextAsync("全部分组");
        await groupSelect.ClickAsync();
        await root.GetByRole(AriaRole.Option, new() { Name = "图片", Exact = true }).ClickAsync();
        await Expect(groupSelect).ToHaveTextAsync("全部分组");
        var gallery = root.Locator("cg-image-gallery").First;
        await Expect(root.GetByText("打开原图", new() { Exact = false })).ToHaveCountAsync(0);
        await Expect(gallery.Locator(".record-image img")).ToBeVisibleAsync();
        await gallery.Locator(".cg-image-gallery__preview-slide").ClickAsync();
        await Expect(gallery.Locator("[data-cg-image-gallery-fullscreen]")).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(gallery.Locator("dialog")).ToBeHiddenAsync();
        var destination = root.Locator("dd a[href='https://example.com/new']");
        await Expect(destination).ToHaveAttributeAsync("target", "_blank");
        await Expect(destination).ToHaveAttributeAsync("rel", "noopener noreferrer");
        await root.Locator("[data-filter=modified]").ClickAsync();
        var tabs = _page.GetByRole(AriaRole.Tab);
        await tabs.First.PressAsync("ArrowRight");
        var raw = _page.Locator(".raw-view");
        await raw.Locator("[data-wrap]").ClickAsync();
        await Expect(raw.Locator("pre")).ToHaveCSSAsync("white-space", "pre");
        await raw.Locator("[data-copy]").ClickAsync();
        Assert.That(await _page.EvaluateAsync<string>("window.copied"), Is.EqualTo("新标题\r\n原文 &amp; <strong>示例</strong>\n新结尾"));
        await raw.Locator("[data-step='1']").ClickAsync();
        await Expect(raw.Locator("output")).ToHaveTextAsync("1 / 2");
        await tabs.First.ClickAsync();
        await Expect(root.Locator("[data-filter=modified]")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(root.Locator("[data-diff-group][open]")).ToHaveCountAsync(2);
        await NoOverflow();
    }

    [Test]
    public async Task PlayedGameReviewLinksTheGameAndShowsTheSubmittedImpressionsEvenWithAnOldApi()
    {
        foreach (var id in new[] { 118, 119, 120 })
        {
            await _page.GotoAsync(Site + "/examine?Id=" + id);
            var summary = _page.Locator(".record-object");
            await Expect(summary.Locator("h2")).ToHaveTextAsync("夏日回响");
            await Expect(summary.GetByRole(AriaRole.Link, new() { Name = "查看游戏词条" }))
                .ToHaveAttributeAsync("href", "/entries/index/42");
            var root = _page.Locator(".record-comparison");
            await Expect(root).ToContainTextAsync("终于通关了，很喜欢结局。");
            await Expect(root).Not.ToContainTextAsync("无变化");
            await Expect(root).Not.ToContainTextAsync("关联内容");
            await Expect(root).Not.ToContainTextAsync("夏日回响");
            if (id == 119)
            {
                await Expect(root.Locator("[data-headings]")).ToBeVisibleAsync();
                await _page.SetViewportSizeAsync(375, 850);
                var sides = root.Locator(".row-side");
                await Expect(sides.First.GetByText("上次通过内容")).ToBeVisibleAsync();
                await Expect(sides.First).ToContainTextAsync("还没通关。");
                await Expect(sides.Last.GetByText("本次通过内容")).ToBeVisibleAsync();
                await Expect(sides.Last).ToContainTextAsync("终于通关了，很喜欢结局。");
            }
            else
            {
                await Expect(root).ToContainTextAsync("提交内容");
                await Expect(root.Locator("[data-diff-bar]")).ToHaveCountAsync(0);
            }
        }
    }

    [Test]
    public async Task HistoryLoadingAndRetryAreDistinct()
    {
        await _page.GotoAsync(Site + "/examine?Id=113");
        await Expect(_page.GetByText("正在重建历史版本…")).ToBeVisibleAsync();
        await Expect(_page.GetByText("历史对比加载失败", new() { Exact = false })).ToBeVisibleAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "重试历史对比" }).ClickAsync();
        await Expect(_page.Locator(".record-comparison")).ToContainTextAsync("历史还原内容");
        await Expect(_page.Locator(".review-content__notice")).ToHaveCountAsync(0);
    }

    [TestCase(1440, "light")]
    [TestCase(360, "dark")]
    public async Task FormattedSourceRetainsOriginalAndLastRowHighlight(int width, string theme)
    {
        await _context.AddCookiesAsync([new() { Name = "cg-theme", Value = theme, Url = Site }]);
        await _page.SetViewportSizeAsync(width, 950);
        await _page.AddInitScriptAsync("""
            Object.defineProperty(navigator, 'clipboard', { value: { writeText: async text => window.copied = text } });
            """);
        await _page.GotoAsync(Site + "/examine?Id=114");
        var root = _page.Locator(".record-comparison");
        var next = root.Locator("[data-step='1']");
        for (var i = 0; i < 3; i++) await next.ClickAsync();
        await Expect(next).ToBeDisabledAsync();
        var last = root.Locator("[data-diff-row]").Last;
        await Expect(last).ToHaveAttributeAsync("data-diff-current", "");
        Assert.That(await last.EvaluateAsync<bool>("""
            el => {
                const frame = getComputedStyle(el, '::after');
                return parseFloat(frame.left) > 0 && parseFloat(frame.right) > 0 &&
                    parseFloat(frame.borderBottomLeftRadius) > 0 && parseFloat(frame.borderWidth) > 0;
            }
            """), Is.True);
        await root.EvaluateAsync("el => window.scrollBy({ top: el.getBoundingClientRect().top - 86, behavior: 'instant' })");
        await root.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), $"highlight-{width}.png") });
        await _page.GetByRole(AriaRole.Tab, new() { Name = "原始数据" }).ClickAsync();
        var raw = _page.Locator(".raw-view");
        await Expect(raw.Locator("[data-pretty] .raw-token--key").First).ToHaveTextAsync("\"Items\"");
        await Expect(raw.Locator("[data-original]")).ToBeHiddenAsync();
        await NoOverflow();
        await raw.EvaluateAsync("el => window.scrollBy({ top: el.getBoundingClientRect().top - 86, behavior: 'instant' })");
        await raw.ScreenshotAsync(new() { Path = Path.Combine(OutputDirectory(), $"json-{width}.png") });
        await raw.Locator("[data-copy]").ClickAsync();
        var source = await _page.EvaluateAsync<string>("window.copied");
        Assert.That(source, Does.StartWith("{\"Items\":[{").And.Contain("第一行\\n第二行").And.Not.Contain("\n"));
        await raw.Locator("[data-format]").ClickAsync();
        await Expect(raw.Locator("[data-original]")).ToBeVisibleAsync();
        Assert.That(await raw.Locator("[data-original]").TextContentAsync(), Is.EqualTo(source));
        await _page.GotoAsync(Site + "/examine?Id=115");
        await _page.GetByRole(AriaRole.Tab, new() { Name = "原始数据" }).ClickAsync();
        await Expect(raw.Locator("[data-pretty] ins")).ToHaveTextAsync("海");
        await raw.Locator("[data-step='1']").ClickAsync();
        await Expect(raw.Locator("[data-pretty] del[data-diff-current]")).ToHaveTextAsync("空");
        await NoOverflow();
    }

    private async Task NoOverflow()
        => Assert.That(await _page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth + 1"), Is.True, $"Horizontal overflow: {_page.Url}");

    private static string OutputDirectory()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root.Parent is not null
               && !Directory.Exists(Path.Combine(root.FullName, ".git"))
               && !File.Exists(Path.Combine(root.FullName, ".git"))) root = root.Parent;
        var path = Path.Combine(root.FullName, ".cache", "examine-screenshots");
        Directory.CreateDirectory(path);
        return path;
    }
}
