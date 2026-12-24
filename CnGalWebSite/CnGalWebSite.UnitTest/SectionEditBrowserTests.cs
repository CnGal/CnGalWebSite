using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CnGalWebSite.UnitTest;

[TestFixture, Explicit("Run Fixtures/examine_api.py and Fixtures/EditorHost first."), Category("Browser")]
public class SectionEditBrowserTests
{
    [TestCase(375)]
    [TestCase(1440)]
    public async Task RecoveryAndLockedSectionRequests(int width)
    {
        const string url = "http://127.0.0.1:5168/entries/edit/42";
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:5361") };
        Assert.That(await http.GetStringAsync("/__fixture"), Does.Contain("cngal-examine-local"));
        await http.PostAsJsonAsync("/__reset", new { });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = width, Height = 900 } });
        page.SetDefaultTimeout(10000);
        await page.RouteAsync("**/*", route => new Uri(route.Request.Url).Host is "127.0.0.1" or "localhost"
            ? route.ContinueAsync() : route.AbortAsync());
        var title = page.Locator("#section-main input:not([type=file],[type=checkbox],[type=hidden])").First;
        var submit = page.GetByRole(AriaRole.Button, new() { Name = "提交审核", Exact = true });
        try
        {
            await page.GotoAsync(url + "?reEditId=1003");
            await Expect(title).ToHaveValueAsync("驳回稿");
            await Expect(page.Locator(".edit-status")).ToContainTextAsync("检查标题 <b>原文</b>");
            await Expect(page.Locator("#section-images")).ToContainTextAsync("正式相册");
            await Expect(page.Locator("#section-images button").First).ToBeDisabledAsync();
            await Expect(page.Locator("fieldset[data-section]")).ToHaveCountAsync(8);
            await page.GotoAsync(url);
            await Expect(title).ToHaveValueAsync("待审稿");
            await page.GotoAsync(url + "?reEditId=1005");
            await Expect(title).ToHaveValueAsync("正式稿");
            await Expect(submit).ToBeDisabledAsync();
            var markdown = page.Locator("#section-mainpage textarea[aria-label='Markdown 原文']");
            await Expect(markdown).ToHaveValueAsync("正式正文");
            await Expect(markdown).ToBeDisabledAsync();
            Assert.That((await http.GetFromJsonAsync<JsonElement[]>("/__section_writes")), Is.Empty);
            await page.GotoAsync(url + "?reEditId=1003");
            await Expect(title).ToHaveValueAsync("驳回稿");
            await markdown.FillAsync("**手动编辑的正文**");
            await page.Locator(".edit-status input").FillAsync("本次说明");
            await submit.ClickAsync();
            await page.WaitForURLAsync("**/entries/index/42");
            var writes = await http.GetFromJsonAsync<JsonElement[]>("/__section_writes");
            Assert.That(writes, Has.Length.EqualTo(7));
            Assert.That(writes!.Any(item => item.GetProperty("path").GetString()!.EndsWith("/editimages")), Is.False);
            var main = writes!.Single(item => item.GetProperty("path").GetString()!.EndsWith("/editmain"));
            Assert.That(main.GetProperty("body").GetProperty("name").GetString(), Is.EqualTo("驳回稿"));
            Assert.That(main.GetProperty("body").GetProperty("note").GetString(), Is.EqualTo("本次说明"));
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
