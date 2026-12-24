using System.Net;
using System.Reflection;
using CnGalWebSite.PublicToolbox.Helpers;
using CnGalWebSite.PublicToolbox.Models;
using CnGalWebSite.PublicToolbox.PostTools;
using Gt3_server_csharp_aspnetcoremvc_bypass.Controllers.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
[NonParallelizable]
public class ArticleImportTests
{
    [Test]
    public async Task SharedClientsDoNotReplayCookiesAndArticleRequestsKeepHttpFailures()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var app = builder.Build();
        app.MapMethods("/cookies", ["GET", "POST"], (HttpContext context) =>
        {
            context.Response.Cookies.Append("test", "previous");
            return context.Request.Headers.ContainsKey("Cookie") ? "replayed" : "clean";
        });
        app.MapGet("/limited", () => Results.StatusCode(429));
        app.MapGet("/empty", () => " \n ");
        await app.StartAsync();

        // The test host may route even loopback requests through a system proxy.
        var proxy = HttpClient.DefaultProxy;
        try
        {
            HttpClient.DefaultProxy = new WebProxy();
            var origin = app.Urls.Single();
            var url = origin + "/cookies";
            Assert.That(await HtmlHelper.GetHtmlAsync(url), Is.EqualTo("clean"));
            Assert.That(HtmlHelper.GetHtml(url), Is.EqualTo("clean"));
            foreach (var name in new[] { "HttpGet", "HttpPost" })
            {
                var request = typeof(GeetestLib).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!
                    .CreateDelegate<Func<string, IDictionary<string, string>, string>>();
                Assert.That(request(url, new Dictionary<string, string>()), Is.EqualTo("clean"));
            }

            var error = Assert.ThrowsAsync<HttpRequestException>(() => HtmlHelper.GetHtmlAsync(origin + "/limited"));
            Assert.That(error!.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.ThrowsAsync<InvalidDataException>(() => HtmlHelper.GetHtmlAsync(origin + "/empty"));
        }
        finally
        {
            HttpClient.DefaultProxy = proxy;
            await app.StopAsync();
        }
    }

    [TestCase("ZhiHu", "", "知乎")]
    [TestCase("ZhiHu", "<div id='root'><div></div></div>", "知乎")]
    [TestCase("ZhiHu", "<div id='root'><main class='App-main'><article><header><h1>只有标题</h1></header></article></main></div>", "知乎")]
    [TestCase("Bilibili", "", "哔哩哔哩")]
    [TestCase("Bilibili", "<div id='app'>login</div>", "哔哩哔哩")]
    [TestCase("Bilibili", "<div id='read-article-holder'><p> </p></div>", "哔哩哔哩")]
    public void InvalidPageReportsMissingBody(string source, string html, string expected)
    {
        var model = new RepostArticleModel();
        var error = Assert.ThrowsAsync<InvalidDataException>(() => Parse(source, model, html));
        Assert.That(error!.Message, Does.Contain(expected));
        Assert.That(model.MainPage, Is.Null);
    }

    [Test]
    public async Task ZhihuKeepsUserTitleAndParsesAuthorAndPublishTime()
    {
        var model = new RepostArticleModel { Title = "自定义标题" };
        await Parse("ZhiHu", model, """
            <div id="root"><div><main class="App-main"><div><article>
              <header><h1>网页标题</h1><span class="AuthorInfo-head">作者</span></header>
              <div class="Post-RichTextContainer"><p>专栏正文</p></div>
              <time>发布于 2024-01-02 18:30</time>
            </article></div></main></div></div>
            """);
        Assert.That(model.MainPage, Does.Contain("专栏正文"));
        Assert.That(model.Title, Is.EqualTo("自定义标题"));
        Assert.That(model.OriginalAuthor, Is.EqualTo("作者"));
        Assert.That(model.PublishTime, Is.EqualTo(new DateTime(2024, 1, 2, 18, 30, 0)));
    }

    [Test]
    public async Task OlderZhihuPagesStillExposeTheBodyWithoutAClassName()
    {
        var model = new RepostArticleModel();
        await Parse("ZhiHu", model, """
            <div id="root"><div><main class="App-main"><div><article>
              <header><h1>标题</h1></header>
              <section><div><div><p>旧版专栏正文</p></div></div></section>
            </article></div></main></div></div>
            """);
        Assert.That(model.MainPage, Does.Contain("旧版专栏正文"));
        Assert.That(model.Title, Is.EqualTo("标题"));
    }

    [Test]
    public async Task BilibiliCanStillUseBodyWhenMetadataIsMissing()
    {
        var model = new RepostArticleModel();
        await Parse("Bilibili", model, """<div id="read-article-holder"><p>专栏正文</p></div>""");
        Assert.That(model.MainPage, Does.Contain("专栏正文"));
        Assert.That(model.Title, Does.Contain("专栏正文"));
    }

    private static Task Parse(string source, RepostArticleModel model, string html)
    {
        var service = new ArticleService(null!, null!, null!, NullLogger<ArticleService>.Instance);
        var parse = typeof(ArticleService).GetMethod($"Proc{source}ArticleFromHtmlAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<RepostArticleModel, string, Task>>(service);
        return parse(model, html);
    }
}
