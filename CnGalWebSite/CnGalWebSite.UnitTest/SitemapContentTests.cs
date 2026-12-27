using CnGalWebSite.APIServer.Application.BackUpArchives;
using CnGalWebSite.APIServer.Application.News;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.APIServer.Models;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.MainSite.Shared.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Xml.Linq;

namespace CnGalWebSite.UnitTest;

public class SitemapContentTests
{
    [Test]
    public void MySqlLimitsArticleTextAndChecksTagRelationsInTheDatabase()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql("Server=127.0.0.1;Database=sitemap", new MySqlServerVersion(new Version(8, 0, 32))).Options);
        // 只生成 SQL，不连接服务器。若在客户端执行条件投影，长文也会被完整加载。
        var articles = SitemapContent.GetArticleCandidates(db.Articles).ToQueryString();
        var tags = SitemapContent.GetTags(db.Tags).Select(tag => tag.Id).ToQueryString();
        Assert.That(articles, Does.Contain("CASE").And.Contain("CHAR_LENGTH").And.Contain("4096").IgnoreCase);
        Assert.That(tags, Does.Contain("EXISTS").IgnoreCase);
    }

    [Test]
    public async Task UpdatePublishesCanonicalPagesWithRealModificationDatesAndLeavesTheOldMapOnFailure()
    {
        var directory = Directory.CreateTempSubdirectory("cngal-sitemap-");
        var path = Path.Combine(directory.FullName, "sitemap.xml");
        try
        {
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
            await db.Database.OpenConnectionAsync();
            await db.Database.EnsureCreatedAsync();
            db.AddRange(
                new Entry { Id = 40, Name = "游戏", Type = EntryType.Game, LastEditTime = new DateTime(2026, 5, 6, 12, 30, 0) },
                new Entry { Id = 41, Name = "隐藏词条", IsHidden = true },
                new Article { Id = 767, Name = "概述", Type = ArticleType.Notice },
                new Article { Id = 7167, Name = "新年快乐", Type = ArticleType.News, OriginalLink = "https://example.org/post", MainPage = "啦啦啦啦" },
                new Tag { Id = 140, Name = "空标签" },
                new Tag { Id = 336, Name = "公开标签", BriefIntroduction = "介绍" },
                new Periphery { Id = 10, Name = "周边" },
                new Video { Id = 20, Name = "视频" });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var environment = WebApplication.CreateEmptyBuilder(new WebApplicationOptions()).Environment;
            environment.WebRootPath = directory.FullName;
            var service = new RealRecordServices(db, new Dictionary<Type, object> { [typeof(IWebHostEnvironment)] = environment })
                .Get<BackUpArchiveService>();
            File.WriteAllText(path, "previous sitemap");
            await service.UpdateSitemap();

            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            var urls = XDocument.Load(path).Element(ns + "urlset")!.Elements(ns + "url")
                .ToDictionary(node => node.Element(ns + "loc")!.Value);
            const string host = "https://www.cngal.org/";
            Assert.That(urls.Keys, Is.EquivalentTo(new[]
            {
                "", "data", "cv", "square", "entries/index/40", "articles/index/767", "tags/index/336", "peripheries/index/10", "videos/index/20"
            }.Select(route => host + route)));
            var game = urls[host + "entries/index/40"];
            Assert.That(game.Elements().Select(e => e.Name.LocalName), Is.EqualTo(new[] { "loc", "lastmod", "changefreq", "priority" }));
            Assert.That(game.Element(ns + "lastmod")?.Value, Is.EqualTo("2026-05-06"));
            Assert.That(urls.Values.Count(node => node.Element(ns + "lastmod") != null), Is.EqualTo(1));

            var published = File.ReadAllBytes(path);
            Assert.Throws<ArgumentException>(() => BackUpArchiveService.PublishSitemap(path,
                [new SitemapModel { Loc = host }, new SitemapModel { Loc = "invalid\u0001" }]));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(published));
            Assert.That(directory.EnumerateFiles().Select(file => file.Name), Is.EqualTo(new[] { "sitemap.xml" }));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task OnlyShortRepostedNewsAndEmptyTagsAreOmittedFromPublicContent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        static Article News(string name, string? body) => new()
        {
            Name = name,
            OriginalLink = "https://example.org/post",
            Type = ArticleType.News,
            MainPage = body
        };

        var developmentLog = News("开发记录", "本次更新增加了新的支线剧情，修复了存档读取时出现的问题，并为所有角色补充了语音。");
        var describedImage = News("附说明的图片", "![](https://example.org/a.png)");
        describedImage.BriefIntroduction = developmentLog.MainPage;
        var duplicate = News("重复短摘要", new string('文', 20));
        duplicate.BriefIntroduction = duplicate.MainPage;
        var release = News("定档", "《测试作品》将于1月15日发售。");
        var adjacent = News("链接后有正文", "https://example.org/1。" + developmentLog.MainPage);
        var boundary = News("达到门槛", new string('文', 32));
        var longPost = News("超过检查范围", new string('！', 4097));
        var dated = News("简介有发行日期", null);
        dated.BriefIntroduction = "已延期至 2027-02-03。";
        var split = News("日期与事件不在同一段", "发售");
        split.BriefIntroduction = "1月15日";
        var original = News("站内原创", "短消息");
        original.IsCreatedByCurrentUser = true;
        var weekly = News("周报", "摘要");
        weekly.OriginalLink = null;
        var notice = News("公告", "公告正文");
        notice.Type = ArticleType.Notice;
        var hidden = News("隐藏文章", longPost.MainPage);
        hidden.IsHidden = true;
        db.AddRange(developmentLog, describedImage, duplicate, release, adjacent, boundary, longPost, dated, split, original, weekly, notice, hidden,
            News("检查上限", new string('！', 4096)),
            News("只有链接", "[试玩](https://example.org/abcdefghijklmnopqrstuvwxyz1234567890)"),
            News("日期只在网址中", "上线 https://example.org/2027-01-01"),
            News("无正文", null), News(" ", longPost.MainPage), News("不足门槛", new string('文', 31) + "！！！"),
            News("图片", "分享图片\n\n![](https://example.org/a-very-long-file-name-that-is-not-article-text.png)"),
            News("下载", "体验版\n\n通过百度网盘分享的文件：Demo.zip\n\n链接: https://example.org/abcdefghijklmnopqrstuvwxyz1234567890\n\n提取码:1234 复制这段内容打开「百度网盘APP 即可获取」"));

        var described = new Tag { Name = "sitemap-description", BriefIntroduction = "简介" };
        var parent = new Tag { Name = "sitemap-parent", InverseParentCodeNavigation = { new Tag { Name = "child" } } };
        var associated = new Tag { Name = "sitemap-associated", Entries = { new Entry { Name = "game" } } };
        db.AddRange(described, parent, associated,
            new Tag { Name = "sitemap-hidden", IsHidden = true, BriefIntroduction = "简介" },
            new Tag { Name = "sitemap-empty", BriefIntroduction = " " },
            new Tag
            {
                Name = "sitemap-invisible-relations",
                InverseParentCodeNavigation = { new Tag { Name = "hidden-child", IsHidden = true } },
                Entries = { new Entry { Name = "hidden-game", IsHidden = true }, new Entry { Name = " " } }
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var articles = await SitemapContent.GetArticlesAsync(db.Set<Article>());
        Assert.That(articles.Select(a => a.Id), Is.EquivalentTo(new[]
        {
            developmentLog.Id, describedImage.Id, release.Id, adjacent.Id, boundary.Id, longPost.Id, dated.Id, original.Id, weekly.Id, notice.Id
        }));
        var tags = await SitemapContent.GetTags(db.Set<Tag>()).Where(t => t.Name.StartsWith("sitemap-"))
            .Select(t => t.Id).ToListAsync();
        Assert.That(tags, Is.EquivalentTo(new[] { described.Id, parent.Id, associated.Id }));
    }

    [TestCase(ArticleType.News, "图文动态", "<p>图文动态</p><img src='a.png'>", "")]
    [TestCase(ArticleType.News, "新作公布。\r\n\r\n欢迎试玩！", "<p>新作公布。欢迎试玩！</p><p><img src='a'></p>", "")]
    [TestCase(ArticleType.News, "欢迎试玩", "<p>欢迎</p><p>试玩</p>", "")]
    [TestCase(ArticleType.News, "新作 Game Jam", "<p>新作 GameJam</p>", "新作 Game Jam")]
    [TestCase(ArticleType.News, "A & B", "<p><strong>A</strong>&nbsp;&amp;<br>B</p>", "")]
    [TestCase(ArticleType.News, "A B", "<p>A</p><p>B</p>", "")]
    [TestCase(ArticleType.News, "AB", "<p>A</p><p>B</p>", "AB")]
    [TestCase(ArticleType.News, "AB", "<p>A<strong>B</strong></p>", "")]
    [TestCase(ArticleType.News, "第一段 第二段", "<p>第一段</p>\n<p>第二段</p>", "")]
    [TestCase(ArticleType.News, "A B", "<p>AB</p>", "A B")]
    [TestCase(ArticleType.News, "独立导语", "<p>正文</p>", "独立导语")]
    [TestCase(ArticleType.News, "图像说明", "<img src='a.png'>", "图像说明")]
    [TestCase(ArticleType.News, "保留摘要", null, "保留摘要")]
    [TestCase(ArticleType.News, "摘要", "<p>摘要之后还有正文</p>", "摘要")]
    [TestCase(ArticleType.Notice, "公告", "<p>公告</p>", "公告")]
    public void OnlyDuplicateVisibleNewsIntroductionsAreSuppressed(ArticleType type, string intro, string? html, string expected)
    {
        Assert.That(ArticleIntroduction.ForDisplay(type, intro, html), Is.EqualTo(expected));
    }

    private const string HeyBox = "https://api.xiaoheihe.cn/v3/bbs/app/api/web/share?link_id=example";

    [Test]
    public void HeyBoxImportKeepsBracketedTextAndDerivesTheSummaryFromTheWholeBody()
    {
        var text = new string('文', 180);
        var (markdown, summary) = NewsService.GetHeyBoxContent(
            $"<p>[公告]欢迎[cube_喜欢]</p><p>{text}后文</p><img src='https://example.org/a.png' />");
        Assert.That(markdown, Does.Contain(text + "后文").And.Contain("https://example.org/a.png"));
        Assert.That(summary, Does.Contain("[公告]欢迎").And.Contain(text + "后文")
            .And.Not.Contain("cube").And.Not.Contain("https://"));
    }

    [Test]
    public void HeyBoxExcerptRetainsLinksImagesAndTheUniquePlainTextBeforeImages()
    {
        const string first = "<p>今晚[cube_喜欢]请<a href='/a'>@玩家1</a><a href='/b'>@玩家2</a>注意查";
        const string images = "</p>\n<p><img src='a'><br><img src='b'></p>";
        const string intro = "今晚\n请@玩家1 @玩家2 注意查收！\r\n还有 <script> & 后文。";
        var result = ArticleIntroduction.ForDisplay(ArticleType.News, intro, first + images, HeyBox);
        Assert.That(result.Introduction, Is.Empty);
        Assert.That(result.BodyHtml, Is.EqualTo(first + "收！<br>还有 &lt;script&gt; &amp; 后文。" + images));
    }

    [TestCase("正文[cube_喜欢]", "<p>正文[cube_喜欢]</p>", "")]
    [TestCase("正文", "<p>正[cube_喜欢][cube_wota]文</p>", "")]
    [TestCase("正文", "<p>正[限定版]文</p>", "正文")]
    [TestCase("正文字数更多", "<img src='a'><p>正文</p>", "正文字数更多")]
    [TestCase("正文字数更多", "<p>正文</p>", "正文字数更多")]
    [TestCase("正文和后文", "<p>正文</p><p>和</p><img src='a'>", "正文和后文")]
    [TestCase("不同的导语", "<p>正文</p><img src='a'>", "不同的导语")]
    [TestCase("图片说明", "<p><img src='a'></p>", "图片说明")]
    public void HeyBoxOnlyIgnoresKnownEmojiAndPreservesAmbiguousIntroductions(string intro, string body, string expected)
    {
        Assert.That(ArticleIntroduction.ForDisplay(ArticleType.News, intro, body, HeyBox), Is.EqualTo((expected, body)));
    }

    [TestCase(null)]
    [TestCase("https://xiaoheihe.cn.example.com/")]
    [TestCase("https://other.example/xiaoheihe.cn")]
    public void OtherSourcesKeepLongerIntroductions(string? link)
    {
        const string html = "<p>开头</p><p><img src='a'></p>";
        Assert.That(ArticleIntroduction.ForDisplay(ArticleType.News, "开头和后文", html, link),
            Is.EqualTo(("开头和后文", html)));
    }
}
