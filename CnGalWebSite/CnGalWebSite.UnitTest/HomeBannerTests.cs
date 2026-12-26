using System.Security.Claims;
using CnGalWebSite.APIServer.Application.Home;
using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.APIServer.Models;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.MainSite.Shared.Components.Features.Examine;
using CnGalWebSite.MainSite.Shared.Components.Layout;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySqlConnector;
using static CnGalWebSite.UnitTest.RecordReviewRegressionTests;

namespace CnGalWebSite.UnitTest;

public class HomeBannerTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 3, 0, 0, DateTimeKind.Utc);
    private static Carousel Row(int id, int? game = null) => new()
    {
        Id = id, Image = $"image-{id}", GameEntryId = game, PublishAt = Now.AddDays(-id)
    };

    private static HomeBannerEditModel Draft(int game = 42) => new()
    {
        GameEntryId = game, Image = $"https://image.cngal.org/banner{game}.jpg", AltText = "公开抢先体验",
        EvidenceUrl = "https://example.org/ea", Note = "审核说明"
    };

    [Test]
    public void CreationMenuFollowsIdentityChanges()
    {
        ClaimsPrincipal User(string role) => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
        string[] Links(ClaimsPrincipal user) => CreateContentItems.VisibleTo(user).Select(i => i.Href).ToArray();
        Assert.That(Links(new ClaimsPrincipal()), Is.Empty);
        Assert.That(Links(User("Admin")), Does.Contain("/lotteries/createlottery").And.Contain("/banners/apply"));
        foreach (var role in new[] { "User", "Editor", "Certified" })
            Assert.That(Links(User(role)), Does.Contain("/banners/apply").And.Not.Contain("/lotteries/createlottery"));
    }

    [TestCase(0), TestCase(1), TestCase(2), TestCase(3), TestCase(110)]
    public void DrawWithoutReplacementAndPublicOdds(int pool)
    {
        var rows = Enumerable.Range(1, pool + 3).Select(i => Row(i)).ToList();
        rows.Add(new Carousel { Image = rows[0].Image });
        rows.Add(new Carousel { Type = CarouselType.Activity, Image = "other" });
        var ranked = HomeBannerSelection.Rank(rows, Now, new Dictionary<int, string>(), x => x);
        var drawn = HomeBannerSelection.Draw(ranked, new Random(23));
        Assert.That(drawn.Take(3).Select(r => r.Id), Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(drawn.Select(c => c.Image).Distinct().Count(), Is.EqualTo(Math.Min(6, pool + 3)));
        var list = new PublishedBanners { Total = ranked.Count, Pinned = ranked.Count(x => x.IsPinned) };
        Assert.That(list.Pool, Is.EqualTo(pool));
        Assert.That(list.Probability, Is.EqualTo(pool == 0 ? (double?)null : Math.Min(3d / pool, 1d)));
    }

    [Test]
    public void ReplacementNeverResurrectsPreviousVersion()
    {
        var old = Row(1, 42);
        old.PublishAt = null;
        old.Priority = 100;
        var next = Row(2, 42);
        next.PublishAt = Now;
        Carousel[] rows = [old, next];
        Assert.That(HomeBannerSelection.Current(rows, Now.AddTicks(-1)).Single(), Is.SameAs(old));
        Assert.That(HomeBannerSelection.Current(rows, Now).Single(), Is.SameAs(next));
        Assert.That(HomeBannerSelection.Rank(rows, Now, new Dictionary<int, string>(), x => x), Is.Empty);
        next.Priority = -1;
        Assert.That(HomeBannerSelection.Current(rows, Now), Is.Empty);
    }

    [Test]
    public void SpecialSlotsRespectReleaseWeeksReplacementAndHalfOpenBoundaries()
    {
        var rows = Enumerable.Range(1, 7).Select(i => Row(i, i)).ToList();
        var games = rows.ToDictionary(c => c.Id, c => c.Image);
        foreach (var row in rows.Skip(3))
        {
            row.PinStartAt = Now.AddHours(row.Id - 7);
            row.PinEndAt = Now.AddDays(1);
        }
        int[] Pinned(DateTime time) => HomeBannerSelection.Rank(rows, time, games, x => x)
            .Where(r => r.IsPinned).Select(r => r.Id).ToArray();
        Assert.That(Pinned(Now), Is.EqualTo(new[] { 4, 5, 6 }));
        Assert.That(Pinned(Now.AddDays(1)), Is.EqualTo(new[] { 1, 2, 3 }));
        rows.RemoveAt(6);
        var pin = new BannerSchedule { PinStartAt = Now.Date, PinEndAt = Now.AddDays(7) };
        Assert.That(HomeBannerSelection.ValidateSchedule(pin, Now, rows, 7, Now), Does.Contain("已满"));
        Assert.That(HomeBannerSelection.ValidateSchedule(pin, Now.AddDays(1), rows, 7, Now), Is.Null);
        rows.Add(new Carousel { Id = 8, GameEntryId = 4, PublishAt = Now });
        Assert.That(HomeBannerSelection.ValidateSchedule(pin, Now, rows, 7, Now), Is.Null);
        Assert.That(HomeBannerSelection.ValidateSchedule(pin, Now, rows, 4, Now), Does.Contain("已有排期"));
    }

    [Test]
    public void ReschedulingChecksThePredecessorUntilItsActualReplacement()
    {
        var original = Row(1, 42);
        original.PinStartAt = Now.AddDays(1);
        original.PinEndAt = Now.AddDays(10);
        var rows = new List<Carousel> { original };
        for (var id = 2; id <= 4; id++)
        {
            var activity = Row(id);
            activity.PinStartAt = Now.AddDays(3);
            activity.PinEndAt = Now.AddDays(5);
            rows.Add(activity);
        }

        string? Check(int day, bool visible = true) =>
            HomeBannerSelection.ValidateSchedule(new(), Now.AddDays(day), rows, 42, Now, visible);

        Assert.That(Check(2), Is.Null);
        Assert.That(Check(6), Does.Contain("已满"));
        Assert.That(Check(6, visible: false), Does.Contain("已满"));
        Assert.That(Check(3), Is.Null);
        var latePin = new BannerSchedule { PinStartAt = Now.AddDays(7), PinEndAt = Now.AddDays(8) };
        Assert.That(HomeBannerSelection.ValidateSchedule(latePin, Now.AddDays(6), rows, 42, Now), Does.Contain("已满"));

        // A hidden version still supersedes its predecessor.
        rows.Add(new Carousel { GameEntryId = 42, PublishAt = Now.AddDays(2), Priority = -1 });
        Assert.That(Check(6), Is.Null);
    }

    [Test]
    public void BannerTimesMustFitTheDisplayOffset()
    {
        var draft = Draft();
        var limit = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-8), DateTimeKind.Utc);
        draft.PublishAt = limit;
        Assert.That(ExaminesAPIController.ValidateBanner(draft), Is.Null);
        draft.PublishAt = limit.AddTicks(1);
        Assert.That(ExaminesAPIController.ValidateBanner(draft), Is.Not.Null);
        Assert.That(HomeBannerSelection.ValidateSchedule(new(), draft.PublishAt, [], 42, Now), Is.Not.Null);
        var pin = new BannerSchedule { PinStartAt = Now, PinEndAt = draft.PublishAt };
        Assert.That(HomeBannerSelection.ValidateSchedule(pin, Now, [], 42, Now), Is.Not.Null);
    }

    [TestCase("javascript:alert(1)"), TestCase("//other.com"), TestCase("https://a@b.com")]
    public void RejectsUnsafeDestinationsAndOffsiteImages(string url)
    {
        var draft = Draft();
        draft.ExternalUrl = url;
        Assert.That(ExaminesAPIController.ValidateBanner(draft), Is.Not.Null);
        draft.ExternalUrl = "https://example.org/store";
        Assert.That(ExaminesAPIController.ValidateBanner(draft), Is.Null);
        draft.Image = "https://image.cngal.org.example.org/banner.png";
        Assert.That(ExaminesAPIController.ValidateBanner(draft), Is.Not.Null);
    }

    private static async Task<ApplicationUser> Seed(AppDbContext db)
    {
        var actor = new ApplicationUser { Id = "author", UserName = "author" };
        db.AddRange(actor, new Entry { Id = 42, Type = EntryType.Game, Name = "游戏" },
            new Entry { Id = 43, Type = EntryType.Game, Name = "新作" },
            new Entry { Id = 44, Type = EntryType.Game, Name = "隐藏", IsHidden = true });
        await db.SaveChangesAsync();
        return actor;
    }

    [Test]
    public async Task ExistingOutOfRangeBannerCanBePreviewedAndRejectedButNotApproved()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var author = await Seed(db);
        var admin = ApprovalServices(db, author).Get<ExaminesAPIController>();
        var draft = Draft();
        await admin.SubmitHomeBanner(draft);
        var record = await db.Examines.SingleAsync();
        draft.PublishAt = new DateTime(9999, 12, 31, 16, 0, 0, DateTimeKind.Utc);
        record.Context = Newtonsoft.Json.JsonConvert.SerializeObject(draft);
        await db.SaveChangesAsync();

        var detail = (await admin.GetExamineViewAsync(record.Id)).Value!;
        Assert.That(detail.AfterModel.Texts.Single().Informations.Single(x => x.DisplayName == "上线时间").DisplayValue,
            Does.Contain("超出有效范围"));
        Assert.That((await admin.ProcAsync(new() { Id = record.Id, IsPassed = true })).Value?.Successful, Is.False);
        Assert.That(await db.Carousels.AnyAsync(), Is.False);
        Assert.That((await admin.ProcAsync(new() { Id = record.Id, IsPassed = false })).Value?.Successful, Is.True);
    }

    [Test]
    public async Task SubmitReviewRejectResubmitAndPublishUseExistingRecords()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var author = await Seed(db);
        db.AddRange(
            new GameRelease { EntryId = 43, Type = GameReleaseType.Official, PublishPlatformType = PublishPlatformType.Other },
            new GameRelease { EntryId = 43, Type = GameReleaseType.Demo, PublishPlatformType = PublishPlatformType.Other, PublishPlatformName = "官网" },
            new GameRelease { EntryId = 43, Type = GameReleaseType.EA, PublishPlatformType = PublishPlatformType.AppStore });
        db.EntryStaffs.AddRange(new EntryStaff { FromEntry = 42, Name = "制作组", PositionGeneral = PositionGeneralType.ProductionGroup },
            new EntryStaff { FromEntry = 43, Name = "制作组", PositionGeneral = PositionGeneralType.ProductionGroup });
        await db.SaveChangesAsync();
        var services = ApprovalServices(db, author);
        var admin = services.Get<ExaminesAPIController>();
        var owner = ApprovalServices(db, author, false).Get<ExaminesAPIController>();
        var other = ApprovalServices(db, new ApplicationUser { Id = "other" }, false).Get<ExaminesAPIController>();
        Assert.That((await owner.SubmitHomeBanner(Draft(44))).Value?.Successful, Is.False);
        Assert.That((await owner.SubmitHomeBanner(Draft())).Value?.Successful, Is.True);
        var reservation = Draft(43);
        reservation.PublishAt = DateTime.UtcNow.AddDays(-1);
        Assert.That((await admin.SubmitHomeBanner(reservation)).Value?.Successful, Is.False);
        reservation.PublishAt = new DateTime(9999, 12, 31, 16, 0, 0, DateTimeKind.Utc);
        Assert.That((await admin.SubmitHomeBanner(reservation)).Value?.Successful, Is.False);
        reservation.PublishAt = DateTime.UtcNow.AddDays(1);
        Assert.That((await admin.SubmitHomeBanner(reservation)).Value?.Successful, Is.True);
        var records = await db.Examines.OrderBy(e => e.Id).ToListAsync();
        Assert.That(records, Has.Count.EqualTo(2));
        Assert.That(records.All(e => e.EntryId == null && e.IsPassed == null), Is.True);
        var id = records[0].Id;
        var second = records[1].Id;
        Assert.That((await admin.GetExamineViewAsync(second)).Value?.Banner.RecentSubmissions.Single(), Does.Contain("制作组"));
        Assert.That((await owner.GetExamineViewAsync(second)).Value?.Banner.RecentSubmissions, Is.Empty);
        var detail = (await admin.GetExamineViewAsync(second)).Value!;
        Assert.That(detail.Banner.Game.Releases.Select(r => r.Name),
            Is.EquivalentTo(new[] { "正式版", "试玩版 · 官网", "抢先体验版 · App Store" }));
        Assert.That(detail.BeforeModel.Pictures, Is.Empty);
        Assert.That(detail.AfterModel.Pictures.Single().Url, Does.Contain("banner43"));
        Assert.That(detail.AfterModel.Outlinks.Select(x => x.Link), Is.EquivalentTo(new[] { "/entries/index/43", reservation.EvidenceUrl }));
        Assert.That(detail.RawContent, Is.EqualTo(records[1].Context));
        Assert.That(detail.AfterModel.Texts.Single().Informations.Single(x => x.DisplayName == "上线时间").DisplayValue,
            Is.EqualTo(reservation.PublishAt.Value.AddHours(8).ToString("yyyy-MM-dd HH:mm")));
        var examineService = services.Get<CnGalWebSite.APIServer.Application.Examines.ExamineService>();
        var query = new CnGalWebSite.APIServer.ExamineX.GetExamineInput { CurrentPage = 1, MaxResultCount = 10 };
        Assert.That((await examineService.GetPaginatedResult(query, userId: author.Id)).TotalCount, Is.Zero);
        query.IncludeOwnBanners = true;
        Assert.That((await examineService.GetPaginatedResult(query, userId: author.Id)).Data.Select(r => r.RelatedId),
            Is.EquivalentTo(new[] { "42", "43" }));
        Assert.That((await examineService.GetUserPendingData(author.Id)).Count, Is.EqualTo(2));
        var anonymous = ApprovalServices(db, null, false).Get<ExaminesAPIController>();
        Assert.That((await anonymous.GetExamineViewAsync(id)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That((await other.GetExamineViewAsync(id)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That((await owner.GetExamineViewAsync(id)).Value?.Banner.Draft.Note, Is.EqualTo("审核说明"));
        Assert.That((await owner.ProcAsync(new() { Id = id })).Result, Is.TypeOf<ForbidResult>());
        Assert.That((await db.Examines.FindAsync(id))!.IsPassed, Is.Null);
        Assert.That((await admin.ProcAsync(new() { Id = id, Comments = "修改图片" })).Value?.Successful, Is.True);
        Assert.That(RecordPresentation.ReEditUrl(Operation.SubmitHomeBanner, 42, id, false, "a", "a"),
            Is.EqualTo($"/banners/apply?reEditId={id}"));
        Assert.That(RecordPresentation.ReEditUrl(Operation.SubmitHomeBanner, 42, id, false, "a", "b"), Is.Null);
        var rejected = (await owner.GetExamineViewAsync(id)).Value!;
        Assert.That(rejected.Comments, Is.EqualTo("修改图片"));
        await owner.SubmitHomeBanner(rejected.Banner.Draft);
        var approve = new ExaminedViewModel { Id = await db.Examines.MaxAsync(e => e.Id), IsPassed = true };
        Assert.That((await admin.ProcAsync(approve)).Value?.Successful, Is.True);
        Assert.That((await admin.ProcAsync(approve)).Value?.Successful, Is.False);
        var scheduled = new ExaminedViewModel { Id = records[1].Id, IsPassed = true };
        Assert.That((await admin.ProcAsync(scheduled)).Value?.Successful, Is.True);
        Assert.That(await db.Messages.CountAsync(), Is.EqualTo(3));
        Assert.That(await db.Carousels.CountAsync(), Is.EqualTo(2));
        var visible = await services.Get<HomeService>().ListPublishedBannersAsync();
        Assert.That(visible.Single().Link, Is.EqualTo("/entries/index/42"));
        var scheduledTime = reservation.PublishAt.Value.AddHours(8).ToString("yyyy-MM-dd HH:mm");
        Assert.That((await admin.GetExamineViewAsync(scheduled.Id)).Value?.Banner.PublicationStatus, Is.EqualTo($"待上线 · {scheduledTime}"));
        Assert.That(await db.Messages.AnyAsync(m => m.Text == "上线时间 " + scheduledTime), Is.True);
        var replacement = Draft();
        replacement.Image = "https://image.cngal.org/replacement.jpg";
        Assert.That((await owner.SubmitHomeBanner(replacement)).Value?.Successful, Is.True);
        var pending = (await admin.GetExamineViewAsync(await db.Examines.MaxAsync(e => e.Id))).Value!;
        Assert.That(pending.BeforeModel.Pictures.Single().Url, Does.Contain("banner42"));
        Assert.That(pending.AfterModel.Pictures.Single().Url, Does.Contain("replacement"));
        // 旧站按审核单 ID 直接通过，已有横幅也应能替换。
        var review = new ExaminedViewModel { Id = pending.Id, IsPassed = true, Comments = "" };
        Assert.That((await admin.ProcAsync(review)).Value?.Successful, Is.True);
        Assert.That((await admin.ProcAsync(review)).Value?.Successful, Is.False);
        Assert.That((await services.Get<HomeService>().ListPublishedBannersAsync()).Single().Image, Does.Contain("replacement"));
        Assert.That((await admin.GetExamineViewAsync(approve.Id)).Value?.Banner.PublicationStatus, Is.EqualTo("已替换"));
        Assert.That(await db.Carousels.CountAsync(), Is.EqualTo(3));
        db.Carousels.Add(new Carousel { GameEntryId = 42, PublishAt = DateTime.UtcNow, Priority = -1 });
        await db.SaveChangesAsync();
        Assert.That(await services.Get<HomeService>().ListPublishedBannersAsync(), Is.Empty);
        Assert.That((await other.GetExamineViewAsync(scheduled.Id)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That((await admin.GetExaminesOverview(approve.Id)).Result, Is.TypeOf<NotFoundObjectResult>());
    }

    [Test, Explicit("Requires a disposable loopback MySQL instance in CNGAL_TEST_MYSQL.")]
    public async Task HomeBannerMySqlMigrationAndConcurrentReviews()
    {
        var connection = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CNGAL_TEST_MYSQL")
            ?? throw new InvalidOperationException("需要独立的本机 MySQL 测试实例。"));
        Assert.That(connection.Server, Is.EqualTo("127.0.0.1"));
        connection.Database = $"banner_test_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseMySql(connection.ConnectionString,
            new MySqlServerVersion(new Version(8, 3, 0)), o => o.UseParameterizedCollectionMode(ParameterTranslationMode.Constant)).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        try
        {
            await db.Database.OpenConnectionAsync();
            var author = await Seed(db);
            await VerifyMigration(db);
            var api = ApprovalServices(db, author).Get<ExaminesAPIController>();
            async Task<long> Submit(int game, DateTime? publishAt = null)
            {
                var draft = Draft(game);
                draft.PublishAt = publishAt;
                Assert.That((await api.SubmitHomeBanner(draft)).Value?.Successful, Is.True);
                return await db.Examines.MaxAsync(e => e.Id);
            }

            async Task<bool> Review(long id)
            {
                await using var session = new AppDbContext(options);
                var reviewer = ApprovalServices(session, author).Get<ExaminesAPIController>();
                var response = await reviewer.ProcAsync(new() { Id = id, IsPassed = true });
                return response.Value!.Successful;
            }

            var first = await Submit(42);
            var same = await Task.WhenAll(Review(first), Review(first));
            Assert.That(same.Count(x => x), Is.EqualTo(1));
            var firstBanner = await db.Carousels.SingleAsync(c => c.GameEntryId == 42);
            var published = await ApprovalServices(db, author).Get<HomeService>().ListPublishedBannersAsync();
            Assert.That(published.Single().Id, Is.EqualTo(firstBanner.Id));
            var slot = DateTime.UtcNow.Date.AddDays(2);
            var a = await Submit(42, slot);
            var b = await Submit(42, slot);
            var competing = await Task.WhenAll(Review(a), Review(b));
            Assert.That(competing.Count(x => x), Is.EqualTo(1));
            Assert.That(await db.Carousels.CountAsync(c => c.GameEntryId == 42 && c.PublishAt == slot), Is.EqualTo(1));
            Assert.That(await db.Examines.CountAsync(e => e.IsPassed == null), Is.EqualTo(1));
            Assert.That(await db.Messages.CountAsync(), Is.EqualTo(2));

            for (var i = 0; i < 2; i++)
                db.Carousels.Add(new Carousel { Image = $"pin{i}", PinStartAt = DateTime.UtcNow.Date, PinEndAt = DateTime.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
            async Task<bool> PinActivity(string name)
            {
                await using var session = new AppDbContext(options);
                var manager = ApprovalServices(session, author).Get<HomeAPIController>();
                var response = await manager.EditCarouselAsync(new CarouselEditModel()
                {
                    Image = name, Type = CarouselType.Home, PinStartAt = DateTime.UtcNow.Date,
                    PinEndAt = DateTime.UtcNow.AddDays(2)
                });
                return response.Value!.Successful;
            }
            var finalSlot = await Task.WhenAll(PinActivity("one"), PinActivity("two"));
            Assert.That(finalSlot.Count(x => x), Is.EqualTo(1));
            Assert.That(await db.Carousels.CountAsync(c => c.PinStartAt != null), Is.EqualTo(3));
            Assert.That(await db.Messages.CountAsync(), Is.EqualTo(2));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task VerifyMigration(AppDbContext db)
    {
        const string prior = "20261201000000_AddAiTagRules";
        const string current = "20261226000000_HomeBannerSchedule";
        var migrator = db.GetService<IMigrator>();
        var down = migrator.GenerateScript(current, prior, MigrationsSqlGenerationOptions.NoTransactions);
        var up = migrator.GenerateScript(prior, current, MigrationsSqlGenerationOptions.NoTransactions);
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE __EFMigrationsHistory (MigrationId varchar(150) PRIMARY KEY, ProductVersion varchar(32))");
        await db.Database.ExecuteSqlRawAsync(down);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Carousels (Type, Link, Priority) VALUES
              (0, '/entries/index/42', 5), (0, 'https://www.cngal.org/entries/index/42', 4),
              (0, 'https://cngal.org/entries/index/43/?ref=x', -1), (0, '/entries/index/44', 0),
              (0, 'https://other.org/entries/index/43', 3), (2, '/entries/index/43', 2);
            """);
        await db.Database.ExecuteSqlRawAsync(up);
        var existing = await db.Carousels.AsNoTracking().ToListAsync();
        Assert.That(existing.Select(c => c.Priority), Is.EquivalentTo(new[] { 5, 4, -1, 0, 3, 2 }));
        Assert.That(existing.All(c => c.GameEntryId == null && c.SourceExamineId == null &&
            c.PublishAt == null && c.PinStartAt == null && c.PinEndAt == null), Is.True);
        await db.Carousels.ExecuteDeleteAsync();
    }
}
