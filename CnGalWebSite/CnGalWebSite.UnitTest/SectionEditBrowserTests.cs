using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CnGalWebSite.UnitTest;

[TestFixture, Explicit("Run Fixtures/examine_api.py and Fixtures/EditorHost first."), Category("Browser")]
public class SectionEditBrowserTests
{
    private const string Url = "http://127.0.0.1:5168/entries/edit/42";

    private static async Task<IPage> OpenPageAsync(IBrowser browser, int width, int height)
    {
        var page = await browser.NewPageAsync(new()
        {
            ViewportSize = new() { Width = width, Height = height },
            HasTouch = width <= 1024,
            ReducedMotion = ReducedMotion.Reduce
        });
        page.SetDefaultTimeout(10000);
        await page.RouteAsync("**/*", route => new Uri(route.Request.Url).Host is "127.0.0.1" or "localhost"
            ? route.ContinueAsync() : route.AbortAsync());
        return page;
    }

    [TestCase(320, 640, "light")]
    [TestCase(768, 1024, "dark")]
    [TestCase(1024, 768, "light")]
    [TestCase(1025, 650, "dark")]
    [TestCase(1366, 768, "light")]
    public async Task SidebarKeepsSubmissionVisibleAndNavigatesToLockedNotice(int width, int height, string theme)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, width, height);
        await page.GotoAsync(Url + "?reEditId=1003");
        await page.EvaluateAsync("theme => document.documentElement.dataset.theme = theme", theme);

        var sidebar = page.Locator("cg-edit-nav");
        var note = sidebar.GetByRole(AriaRole.Textbox, new() { Name = "本次提交说明", Exact = true });
        await Expect(note).ToHaveValueAsync("");
        await Expect(page.GetByRole(AriaRole.Textbox, new() { Name = "本次提交说明" })).ToHaveCountAsync(1);
        await Expect(sidebar.GetByRole(AriaRole.Button, new() { Name = "提交审核" })).ToBeInViewportAsync(new() { Ratio = 1 });
        var bounds = (await sidebar.BoundingBoxAsync())!;
        var status = (await page.Locator(".cg-edit-status").BoundingBoxAsync())!;
        if (width <= 1024)
        {
            Assert.That(bounds.Y + bounds.Height, Is.LessThanOrEqualTo(status.Y));
            Assert.That(bounds.X, Is.EqualTo(status.X).Within(1));
            var gutter = await page.Locator(".fixture-content").EvaluateAsync<float>("el => parseFloat(getComputedStyle(el).paddingLeft)");
            Assert.That(bounds.X, Is.EqualTo(gutter).Within(1));
            Assert.That(await sidebar.Locator("button, nav a").EvaluateAllAsync<bool>(
                "els => els.filter(el => el.getClientRects().length).every(el => el.offsetHeight >= 44 && el.offsetWidth >= 44)"), Is.True);
        }
        else
        {
            Assert.That(bounds.X + bounds.Width, Is.LessThan(status.X));
            Assert.That(bounds.Y, Is.EqualTo(status.Y).Within(1));
        }
        Assert.That(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"), Is.True);
        if (width == 1366)
            Assert.That(await sidebar.Locator(".cg-edit-sidebar__body").EvaluateAsync<bool>("el => el.scrollHeight <= el.clientHeight"), Is.True);
        var images = page.Locator("#section-main .cg-image-upload");
        await Expect(images).ToHaveCountAsync(4);
        var firstRow = await images.EvaluateAllAsync<int>("els => els.filter(el => el.offsetTop === els[0].offsetTop).length");
        Assert.That(firstRow, Is.AnyOf(1, 2, 4));
        await sidebar.GetByRole(AriaRole.Button, new() { Name = "从 Steam 导入信息" }).ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "导入 Steam 信息" });
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "取消" }).ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();

        var album = sidebar.Locator("a[href='#section-images']");
        await Expect(album).ToContainTextAsync("只读");
        await album.ClickAsync();
        await Expect(album).ToHaveAttributeAsync("aria-current", "location");
        var notice = page.GetByText("相册 · 只读");
        await Expect(notice).ToBeInViewportAsync(new() { Ratio = 1 });
        Assert.That((await notice.BoundingBoxAsync())!.Y, Is.GreaterThanOrEqualTo((await page.Locator(".fixture-header").BoundingBoxAsync())!.Height));
        await page.GetByText("查看并复制正式内容").ClickAsync();
        await Expect(page.Locator("details[open] pre")).ToContainTextAsync("正式相册");
        if (width > 1024) await Expect(note).ToBeInViewportAsync(new() { Ratio = 1 });
    }

    [TestCase(375)]
    [TestCase(1440)]
    public async Task RecoveryAndLockedSectionRequests(int width)
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:5361") };
        Assert.That(await http.GetStringAsync("/__fixture"), Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("/__reset", new { });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, width, 900);
        var sidebar = page.Locator("cg-edit-nav");
        var note = sidebar.GetByRole(AriaRole.Textbox, new() { Name = "本次提交说明", Exact = true });
        var title = page.Locator("#section-main input:not([type=file],[type=checkbox],[type=hidden])").First;
        var submit = page.GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true });
        try
        {
            await page.GotoAsync(Url + "?reEditId=0&type=Game");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "加载失败" })).ToBeVisibleAsync();
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "重试" })).ToBeEnabledAsync();
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "查看原记录" })).ToHaveAttributeAsync("href", "/examine?Id=0");
            await page.GetByRole(AriaRole.Button, new() { Name = "进入普通编辑" }).ClickAsync();
            await page.WaitForURLAsync(Url + "?type=Game");
            await Expect(title).ToHaveValueAsync("待审稿");
            await page.GotoAsync(Url + "?reEditId=1003");
            await Expect(title).ToHaveValueAsync("驳回稿");
            await Expect(page.Locator(".cg-edit-status")).ToContainTextAsync("检查标题 <b>原文</b>");
            await Expect(page.Locator(".cg-edit-status")).ToContainTextAsync("上次说明");
            await Expect(note).ToHaveValueAsync("");
            await Expect(page.Locator("#section-images")).ToContainTextAsync("正式相册");
            await Expect(page.Locator("#section-images button").First).ToBeDisabledAsync();
            await Expect(page.Locator("fieldset[data-section]")).ToHaveCountAsync(8);
            await page.GotoAsync(Url);
            await Expect(title).ToHaveValueAsync("待审稿");
            await Expect(page.Locator(".cg-edit-status")).ToHaveCountAsync(0);
            await note.FillAsync("仅填写说明");
            await sidebar.GetByRole(AriaRole.Button, new() { Name = "刷新状态" }).ClickAsync();
            await Expect(page.Locator(".cg-edit-status")).ToContainTextAsync("分区状态已刷新");
            await page.ReloadAsync();
            await Expect(note).ToHaveValueAsync("仅填写说明");
            await page.GotoAsync(Url + "?reEditId=1005");
            await Expect(title).ToHaveValueAsync("正式稿");
            await Expect(submit).ToBeDisabledAsync();
            await Expect(note).ToBeDisabledAsync();
            await Expect(sidebar.GetByRole(AriaRole.Button, new() { Name = "从 Steam 导入信息" })).ToBeDisabledAsync();
            var markdown = page.Locator("#section-mainpage textarea[aria-label='Markdown 原文']");
            await Expect(markdown).ToHaveValueAsync("正式正文");
            await Expect(markdown).ToBeDisabledAsync();
            Assert.That((await http.GetFromJsonAsync<JsonElement[]>("/__section_writes")), Is.Empty);
            await page.GotoAsync(Url + "?reEditId=1003");
            await Expect(title).ToHaveValueAsync("驳回稿");
            await Expect(note).ToHaveValueAsync("");
            await markdown.FillAsync("**手动编辑的正文**");
            await note.FillAsync("本次说明\n补充正文");
            await submit.ClickAsync();
            await page.WaitForURLAsync("**/entries/index/42");
            var writes = await http.GetFromJsonAsync<JsonElement[]>("/__section_writes");
            Assert.That(writes, Has.Length.EqualTo(7));
            Assert.That(writes!.Any(item => item.GetProperty("path").GetString()!.EndsWith("/editimages")), Is.False);
            var main = writes!.Single(item => item.GetProperty("path").GetString()!.EndsWith("/editmain"));
            Assert.That(main.GetProperty("body").GetProperty("name").GetString(), Is.EqualTo("驳回稿"));
            Assert.That(writes.All(item => item.GetProperty("body").GetProperty("note").GetString() == "本次说明\n补充正文"), Is.True);
            var body = writes.Single(item => item.GetProperty("path").GetString()!.EndsWith("/editmainpage"));
            Assert.That(body.GetProperty("body").GetProperty("context").GetString(), Is.EqualTo("**手动编辑的正文**"));
            Assert.That(main.GetProperty("version").GetString(), Is.EqualTo("\"v1\""));
        }
        catch
        {
            TestContext.Progress.WriteLine((await page.Locator("body").InnerTextAsync()).Take(1000).ToArray());
            throw;
        }
    }
}
