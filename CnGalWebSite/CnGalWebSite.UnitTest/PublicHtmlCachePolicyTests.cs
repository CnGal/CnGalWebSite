using System.Security.Claims;
using CnGalWebSite.MainSite.Services;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.SDK.MainSite;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class PublicHtmlCachePolicyTests
{
    private static DefaultHttpContext CreateContext(IServiceProvider services, string path)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        services.GetRequiredService<PageResponseState>().Succeeded();
        return context;
    }

    [TestCase("/", 300)]
    [TestCase("/entries/index/42", 1800)]
    [TestCase("/Articles/Index/767/", 1800)]
    [TestCase("/videos/index/3000000000", 1800)]
    [TestCase("/tags/index/46", 600)]
    [TestCase("/entries/index/42/edit", 300)]
    [TestCase("/entries/index/bad", 300)]
    [TestCase("/tags/index/46/extra", 300)]
    [TestCase("/search", 300)]
    public void SharedLifetimeDependsOnDetailRoute(string path, int seconds)
    {
        using var services = new ServiceCollection().AddSingleton<PageResponseState>().BuildServiceProvider();
        var context = CreateContext(services, path);
        context.Request.Headers.Cookie = "cg-theme=dark; cg-ai-guide=dismissed; _clck=a; _clsk=b; acw_tc=c; cdn_sec_tc=d";
        Assert.That(PublicHtmlCachePolicy.GetCacheControl(context),
            Is.EqualTo($"public, s-maxage={seconds}, max-age=0, must-revalidate"));
    }

    [Test]
    public void NewSsrCookieNamesMustUseTheEdgeBypassPrefix()
    {
        Assert.That(MainSiteCookieNames.SsrPrefix, Is.EqualTo("cg-ssr-"));
        Assert.That(MainSiteCookieNames.Authentication, Is.EqualTo("__Host-cngal-main-site"));
        Assert.That(MainSiteCookieNames.Ssr.AiContent, Is.EqualTo("cg-ai-content"));
        Assert.That(MainSiteCookieNames.Ssr.MiniMode, Is.EqualTo("cg-mini-mode"));
        foreach (var field in typeof(MainSiteCookieNames.Ssr).GetFields())
        {
            var name = (string)field.GetValue(null)!;
            if (name is not ("cg-ai-content" or "cg-mini-mode"))
                Assert.That(name, Does.StartWith("cg-ssr-"), field.Name);
            Assert.That(MainSiteCookieNames.RequiresPrivateResponse(name), Is.True, field.Name);
        }
    }

    [TestCase("cg-ssr-language", true)]
    [TestCase("CG-SSR-Language", true)]
    [TestCase("CG-AI-Content", true)]
    [TestCase("CG-Mini-Mode", true)]
    [TestCase("__Host-cngal-main-siteC1", true)]
    [TestCase("cg-theme", false)]
    [TestCase("cg-ai-guide", false)]
    public void RecognizesPersonalizedNames(string name, bool expected)
    {
        Assert.That(MainSiteCookieNames.RequiresPrivateResponse(name), Is.EqualTo(expected));
    }

    [TestCase("cg-ssr-language=zh")]
    [TestCase("CG-SSR-Language=zh")]
    [TestCase("cg-theme=dark; cg-ssr-filter=on")]
    [TestCase("_clck=test; cg-ssr-language=zh; cg-ai-guide=dismissed")]
    [TestCase("cg-ui-unreviewed=1")]
    [TestCase("CG-AI-Content=v1:only")]
    [TestCase("CG-Mini-Mode=true")]
    [TestCase("__Host-cngal-main-site=test")]
    [TestCase("__Host-cngal-main-siteC1=test")]
    [TestCase("cg-ai-content=v1:hide")]
    [TestCase("cg-mini-mode=true")]
    [TestCase("_clck=a; unknown=b")]
    public void PersonalCookiesPreventSharing(string cookie)
    {
        using var services = new ServiceCollection().AddSingleton<PageResponseState>().BuildServiceProvider();
        var context = CreateContext(services, "/entries/index/42");
        context.Request.Headers.Cookie = cookie;
        Assert.That(PublicHtmlCachePolicy.GetCacheControl(context), Is.EqualTo("private, no-store"));
    }

    [Test]
    public void DetailLifetimeNeverOverridesSharingGuards()
    {
        Action<DefaultHttpContext>[] cases =
        [
            c => c.Request.Headers.Authorization = "Bearer test",
            c => c.Request.QueryString = new QueryString("?a=1&ref=gov"),
            c => c.Request.QueryString = new QueryString("?source=abc&REF=gov"),
            c => c.User = new ClaimsPrincipal(new ClaimsIdentity("test")),
            c => c.Response.Headers.SetCookie = "session=test",
            c => c.Request.Method = HttpMethods.Post,
            c => c.Response.StatusCode = 404,
            c => c.RequestServices.GetRequiredService<PageResponseState>().Begin(),
            c => c.RequestServices.GetRequiredService<PageResponseState>().Failed(503)
        ];
        foreach (var configure in cases)
        {
            using var services = new ServiceCollection().AddSingleton<PageResponseState>().BuildServiceProvider();
            var context = CreateContext(services, "/articles/index/767");
            configure(context);
            Assert.That(PublicHtmlCachePolicy.GetCacheControl(context), Is.EqualTo("private, no-store"));
        }
    }
}
