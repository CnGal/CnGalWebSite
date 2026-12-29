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

    [TestCase(375)]
    [TestCase(1280)]
    public async Task GameRoleBatchFromBrowser(int width)
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:5361") };
        Assert.That(await http.GetStringAsync("/__fixture"), Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("/__reset", new { });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, width, 900);
        await page.GotoAsync("http://127.0.0.1:5168/entries/create");
        await page.Locator("#section-main input:not([type=file],[type=checkbox],[type=hidden])").First.FillAsync("新游戏");
        await page.Locator("#section-game-roles").GetByText("新建角色").ClickAsync();
        var modal = page.Locator("dialog[open]").Last;
        var name = modal.Locator(".role-form input:not([type=file],[type=checkbox],[type=hidden])").First;
        await name.FillAsync("甲");
        await modal.GetByText("完成并继续添加").ClickAsync();
        await Expect(name).ToHaveValueAsync("");
        await name.FillAsync("甲");
        await modal.GetByText("完成", new() { Exact = true }).ClickAsync();
        await Expect(modal).ToContainTextAsync("该唯一名称已在角色列表中");
        await name.FillAsync("乙");
        await modal.GetByText("完成", new() { Exact = true }).ClickAsync();
        await Expect(page.Locator(".role-row")).ToHaveCountAsync(2);
        await page.Locator("cg-edit-nav").GetByRole(AriaRole.Button, new() { Name = "取消", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("http://127.0.0.1:5168/");
        await page.GotoAsync("http://127.0.0.1:5168/entries/create");
        await Expect(page.Locator(".role-row")).ToHaveCountAsync(2);
        await page.Locator("cg-edit-nav").GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/entries/index/42");
        var writes = await http.GetFromJsonAsync<JsonElement[]>("/__section_writes");
        var write = writes!.Single();
        Assert.That(write.GetProperty("path").GetString(), Is.EqualTo("/api/entries/submitgamewithroles"));
        var roles = write.GetProperty("body").GetProperty("roles");
        Assert.That(roles.GetArrayLength(), Is.EqualTo(2));
        Assert.That(roles[1].GetProperty("data").GetProperty("main").GetProperty("name").GetString(), Is.EqualTo("乙"));
    }

    [Test]
    public async Task GameRoleRecoveryBadgeAndStableButtons()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 1440, 900);
        var nav = page.Locator("cg-edit-nav a[href='#section-game-roles']");
        await page.GotoAsync(Url + "?reEditId=1003");
        await Expect(nav).ToHaveTextAsync("登场角色");
        await page.GotoAsync(Url + "?reEditId=1007");
        await Expect(nav.Locator(".cg-edit-nav-item__badge--recovered")).ToContainTextAsync("重编");
        var roles = page.Locator("#section-game-roles");
        await Expect(roles).ToContainTextAsync("驳回重编");
        await roles.EvaluateAsync("""
            section => {
                window.changedButtons = [];
                const watch = new MutationObserver(records => window.changedButtons.push(...records.map(r => r.attributeName)));
                for (const button of section.querySelectorAll('button'))
                    watch.observe(button, {attributeFilter: ['disabled', 'aria-busy'], childList: true});
            }
            """);
        await roles.GetByRole(AriaRole.Button, new() { Name = "编辑 共享角色" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "编辑角色" })).ToBeVisibleAsync();
        Assert.That(await page.EvaluateAsync<int>("window.changedButtons.length"), Is.Zero);
    }

    [Test]
    public async Task GameRoleExistingProfileFromBrowser()
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:5361") };
        Assert.That(await http.GetStringAsync("/__fixture"), Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("/__reset", new { });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 375, 850);
        await page.GotoAsync(Url);
        var roles = page.Locator("#section-game-roles");
        await roles.GetByRole(AriaRole.Combobox).ClickAsync();
        await page.GetByRole(AriaRole.Option, new() { Name = "共享角色" }).ClickAsync();
        await roles.GetByText("关联已有角色").ClickAsync();
        await roles.GetByText("编辑", new() { Exact = true }).ClickAsync();
        var modal = page.Locator("dialog[open]").Last;
        await Expect(modal).ToContainTextAsync("旧作");
        await modal.GetByPlaceholder("角色简介").FillAsync("共享资料修改");
        await modal.GetByText("完成", new() { Exact = true }).ClickAsync();
        await Expect(roles).ToContainTextAsync("已修改");
        await roles.GetByText("编辑", new() { Exact = true }).ClickAsync();
        await modal.GetByPlaceholder("角色简介").FillAsync("取消的修改");
        await modal.GetByText("取消", new() { Exact = true }).ClickAsync();
        await Expect(modal).ToHaveCountAsync(0);
        await page.Locator("cg-edit-nav").GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/entries/index/42");
        var writes = await http.GetFromJsonAsync<JsonElement[]>("/__section_writes");
        var body = writes!.Single().GetProperty("body");
        Assert.That(body.GetProperty("game").GetProperty("revisions").EnumerateObject().Count(), Is.EqualTo(1));
        var role = body.GetProperty("roles")[0];
        Assert.That(role.GetProperty("data").GetProperty("id").GetInt32(), Is.EqualTo(43));
        Assert.That(role.GetProperty("revisions").EnumerateObject().Count(), Is.EqualTo(1));
        Assert.That(role.GetProperty("data").GetProperty("main").GetProperty("briefIntroduction").GetString(), Is.EqualTo("共享资料修改"));
    }

    [Test]
    public async Task CreationNoteSurvivesDraftRecoveryAndIsSentWithTheEntry()
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:5361") };
        Assert.That(await http.GetStringAsync("/__fixture"), Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("/__reset", new { });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 375, 900);
        const string create = "http://127.0.0.1:5168/entries/create";
        await page.GotoAsync(create);
        var sidebar = page.Locator("cg-edit-nav");
        var guide = sidebar.GetByRole(AriaRole.Link, new() { Name = "词条编辑规范" });
        await Expect(guide).ToHaveAttributeAsync("href", "/articles/index/2");
        await Expect(guide).ToHaveAttributeAsync("target", "_blank");
        var note = sidebar.GetByRole(AriaRole.Textbox, new() { Name = "本次提交说明", Exact = true });
        await Expect(note).ToBeEnabledAsync();
        const string description = "根据官网创建词条\n补充发行信息";
        await note.FillAsync(description);
        await sidebar.GetByRole(AriaRole.Button, new() { Name = "取消", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("http://127.0.0.1:5168/");
        await page.GotoAsync(create);
        await Expect(note).ToHaveValueAsync(description);
        var title = page.Locator("#section-main input:not([type=file],[type=checkbox],[type=hidden])").First;
        await title.FillAsync("新建测试词条");
        await sidebar.GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/entries/index/42");
        var writes = await http.GetFromJsonAsync<JsonElement[]>("/__section_writes");
        var creation = writes!.Single();
        Assert.That(creation.GetProperty("path").GetString(), Is.EqualTo("/api/entries/establishentry"));
        Assert.That(creation.GetProperty("body").GetProperty("note").GetString(), Is.EqualTo(description));
    }

    [Test]
    public async Task HistoricalTagOutsideTheCurrentTypeDoesNotBlockSubmission()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 375, 900);
        await page.GotoAsync(Url + "?reEditId=1006");
        var tags = page.Locator("#section-tags");
        await Expect(tags.GetByPlaceholder("输入标签名称")).ToHaveValueAsync("短发");
        await Expect(tags).ToContainTextAsync("可以保留或移除");
        await Expect(tags.GetByRole(AriaRole.Status)).ToHaveCountAsync(0);
        await page.GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/entries/index/42");
    }

    [Test]
    public async Task TagChoicesFollowEntryTypeAndKeepInputUntilCorrected()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 1440, 900);
        await page.GotoAsync(Url);
        var tags = page.Locator("#section-tags");
        var tree = tags.GetByRole(AriaRole.Tree);
        var input = tags.GetByPlaceholder("输入标签名称");
        await Expect(tree).ToHaveTextAsync("题材");
        await tree.GetByText("题材").ClickAsync();
        await tree.GetByText("校园题材").ClickAsync();
        await Expect(input).ToHaveValueAsync("校园题材");
        await page.Locator("#section-main").GetByRole(AriaRole.Button, new() { Name = "角色", Exact = true }).ClickAsync();
        await Expect(tree).ToHaveTextAsync("短发");
        await Expect(input).ToHaveValueAsync("校园题材");
        await Expect(tags.GetByRole(AriaRole.Status)).ToContainTextAsync("校园题材");
        await page.GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true }).ClickAsync();
        await Expect(page.Locator(".cg-toast-container")).ToContainTextAsync("标签校验失败");
        await input.FillAsync("");
        await Expect(tags.GetByRole(AriaRole.Option)).ToHaveTextAsync(new[] { "短发" });
        await input.FillAsync("校园题材");
        await input.BlurAsync();
        await Expect(input).ToHaveValueAsync("");
        await input.ClickAsync();
        await tags.GetByRole(AriaRole.Option).ClickAsync();
        await Expect(input).ToHaveValueAsync("短发");
        await Expect(tags.GetByRole(AriaRole.Status)).ToHaveCountAsync(0);
    }

    [TestCase(320, 640, "light")]
    [TestCase(768, 1024, "dark")]
    [TestCase(1024, 768, "light")]
    [TestCase(1025, 900, "dark")]
    [TestCase(1366, 900, "light")]
    public async Task SidebarLayoutAndLockedSectionNavigation(int width, int height, string theme)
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
        await Expect(sidebar.GetByRole(AriaRole.Link, new() { Name = "词条编辑规范" })).ToHaveAttributeAsync("href", "/articles/index/2");
        await Expect(sidebar.GetByRole(AriaRole.Button, new() { Name = "提交审核" })).ToBeVisibleAsync();
        var firstSection = (await page.Locator("#section-main").BoundingBoxAsync())!;
        if (width <= 1024)
        {
            var navBounds = (await sidebar.Locator(".cg-edit-sidebar__nav").BoundingBoxAsync())!;
            var actionsBounds = (await sidebar.Locator(".cg-edit-sidebar__actions").BoundingBoxAsync())!;
            var footerBounds = (await sidebar.Locator(".cg-edit-sidebar__footer").BoundingBoxAsync())!;
            Assert.That(navBounds.Y + navBounds.Height, Is.LessThanOrEqualTo(firstSection.Y + 1));
            Assert.That(footerBounds.Y, Is.GreaterThanOrEqualTo(firstSection.Y + firstSection.Height - 1));
            Assert.That(actionsBounds.Y + actionsBounds.Height, Is.InRange(height - 2, height + 2));
        }
        else
        {
            var bounds = (await sidebar.BoundingBoxAsync())!;
            Assert.That(bounds.X + bounds.Width, Is.LessThan(firstSection.X));
            Assert.That(bounds.Y, Is.EqualTo(firstSection.Y).Within(1));
        }
        Assert.That(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"), Is.True);
        await Expect(sidebar).ToContainTextAsync("驳回记录 #1003");
        await Expect(page.Locator(".cg-edit-section__badge--recovered").First).ToContainTextAsync("重编");
        var images = page.Locator("#section-main .cg-image-upload");
        await Expect(images).ToHaveCountAsync(4);
        await sidebar.GetByRole(AriaRole.Button, new() { Name = "导入信息" }).ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "导入 Steam 信息" });
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "取消" }).ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();

        var album = sidebar.Locator("a[href='#section-images']");
        await Expect(album).ToContainTextAsync("只读");
        await Expect(sidebar).ToContainTextAsync("部分分区只读");
        await album.ClickAsync();
        await Expect(album).ToHaveAttributeAsync("aria-current", "location");
        var badge = page.Locator(".cg-edit-section:has(#section-images) .cg-edit-section__badge--lock");
        await Expect(badge).ToBeInViewportAsync(new() { Ratio = 1 });
        Assert.That((await badge.BoundingBoxAsync())!.Y, Is.GreaterThanOrEqualTo((await page.Locator(".fixture-header").BoundingBoxAsync())!.Height));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlineSubmissionSurvivesStorageFailureAndPreservesUnownedDraft(bool blockReads)
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:5361") };
        Assert.That(await http.GetStringAsync("/__fixture"), Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("/__reset", new { });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 1440, 900);
        await page.AddInitScriptAsync($$$"""
            if (location.pathname === '/entries/edit/42') {
                localStorage.setItem('EntryDraft_Edit_42', '{"id":42,"main":{"id":42,"name":"unowned"}}');
                const blocked = {{{(blockReads ? "true" : "false")}}};
                for (const method of blocked ? ['getItem', 'setItem', 'removeItem'] : ['setItem']) {
                    const original = Storage.prototype[method];
                    Storage.prototype[method] = function (key, ...args) {
                        if (key === 'EntryDraft_Edit_42_editor-test')
                            throw new DOMException('storage failure', blocked ? 'SecurityError' : 'QuotaExceededError');
                        return original.call(this, key, ...args);
                    };
                }
            }
            """);
        await page.GotoAsync(Url);
        var title = page.Locator("#section-main input:not([type=file],[type=checkbox],[type=hidden])").First;
        await Expect(title).ToHaveValueAsync("待审稿");
        await title.FillAsync("本次输入");
        await title.BlurAsync();
        await page.Locator("cg-edit-nav").GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/entries/index/42");
        var writes = await http.GetFromJsonAsync<JsonElement[]>("/__section_writes");
        Assert.That(writes, Has.Length.EqualTo(7));
        var main = writes!.Single(w => w.GetProperty("path").GetString()!.EndsWith("/editmain"));
        Assert.That(main.GetProperty("body").GetProperty("name").GetString(), Is.EqualTo("本次输入"));
        Assert.That(await page.EvaluateAsync<string>("localStorage.getItem('EntryDraft_Edit_42')"),
            Is.EqualTo("""{"id":42,"main":{"id":42,"name":"unowned"}}"""));
    }

    [Test]
    public async Task StaleDraftKeepsInputAndOldVersionUntilConfirmed()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await OpenPageAsync(browser, 1440, 900);
        await page.GotoAsync(Url);
        var title = page.Locator("#section-main input:not([type=file],[type=checkbox],[type=hidden])").First;
        var sidebar = page.Locator("cg-edit-nav");
        var refresh = sidebar.GetByRole(AriaRole.Button, new() { Name = "刷新状态", Exact = true });
        await Expect(title).ToHaveValueAsync("待审稿");
        await title.FillAsync("Unsent title");
        await title.BlurAsync();
        await refresh.ClickAsync();
        await page.WaitForFunctionAsync("() => localStorage.getItem('EntryDraft_Edit_42_editor-test')?.includes('Unsent title')");
        await page.EvaluateAsync("() => { const key = 'EntryDraft_Edit_42_editor-test'; localStorage.setItem(key, localStorage.getItem(key).replaceAll('v1', 'v0')); }");
        await page.ReloadAsync();
        await Expect(title).ToHaveValueAsync("Unsent title");
        await Expect(sidebar).ToContainTextAsync("版本冲突");
        await refresh.ClickAsync();
        await Expect(page.Locator(".cg-toast-container")).ToContainTextAsync("分区状态已更新");
        Assert.That(await page.EvaluateAsync<string>("localStorage.getItem('EntryDraft_Edit_42_editor-test')"), Does.Contain("v0"));
        await sidebar.GetByRole(AriaRole.Button, new() { Name = "保留我的输入" }).ClickAsync();
        var confirmDialog = page.GetByRole(AriaRole.Dialog, new() { Name = "保留我的输入" });
        await Expect(confirmDialog).ToBeVisibleAsync();
        await confirmDialog.GetByRole(AriaRole.Button, new() { Name = "确认保留" }).ClickAsync();
        await Expect(sidebar).Not.ToContainTextAsync("版本冲突");
        await Expect(title).ToHaveValueAsync("Unsent title");
        Assert.That(await page.EvaluateAsync<string>("localStorage.getItem('EntryDraft_Edit_42_editor-test')"),
            Does.Contain("Unsent title").And.Contain("v1").And.Not.Contain("v0"));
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
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "查看原记录" })).ToHaveAttributeAsync("href", "/examine?Id=0");
            await page.GetByRole(AriaRole.Link, new() { Name = "进入普通编辑" }).ClickAsync();
            await page.WaitForURLAsync(Url + "?type=Game");
            await Expect(title).ToHaveValueAsync("待审稿");
            await page.GotoAsync(Url + "?reEditId=1003");
            await Expect(title).ToHaveValueAsync("驳回稿");
            await Expect(page.Locator(".cg-edit-status")).ToHaveCountAsync(0);
            await Expect(sidebar).ToContainTextAsync("检查标题 <b>原文</b>");
            await Expect(sidebar).ToContainTextAsync("上次说明");
            await Expect(note).ToHaveValueAsync("");
            await Expect(page.Locator("#section-images")).ToContainTextAsync("正式相册");
            await Expect(page.Locator("#section-images button").First).ToBeDisabledAsync();
            await Expect(page.Locator("fieldset[data-section]")).ToHaveCountAsync(8);
            await page.GotoAsync(Url);
            await Expect(title).ToHaveValueAsync("待审稿");
            await Expect(page.Locator(".cg-edit-status")).ToHaveCountAsync(0);
            await note.FillAsync("仅填写说明");
            await sidebar.GetByRole(AriaRole.Button, new() { Name = "刷新状态" }).ClickAsync();
            await Expect(page.Locator(".cg-edit-status")).ToHaveCountAsync(0);
            await Expect(page.Locator(".cg-toast-container")).ToContainTextAsync("分区状态已刷新");
            await page.ReloadAsync();
            await Expect(note).ToHaveValueAsync("仅填写说明");
            await page.GotoAsync(Url + "?reEditId=1005");
            await Expect(title).ToHaveValueAsync("正式稿");
            await Expect(submit).ToBeDisabledAsync();
            await Expect(note).ToBeDisabledAsync();
            await Expect(sidebar.GetByRole(AriaRole.Button, new() { Name = "导入信息" })).ToBeDisabledAsync();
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
