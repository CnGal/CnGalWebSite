using System.Reflection;
using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.ExamineModel.Entries;
using CnGalWebSite.DataModel.ExamineModel.Peripheries;
using CnGalWebSite.DataModel.ExamineModel.Shared;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace CnGalWebSite.UnitTest;

public class RecordReviewRegressionTests
{
    private SqliteConnection keeper = null!;
    private DbContextOptions<AppDbContext> options = null!;
    private const string AuthorId = "review-editor";

    [SetUp]
    public async Task SetUp()
    {
        var connectionString = $"Data Source=review_{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;
        await using var db = Context();
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = AuthorId, UserName = "review-editor" });
        db.EntryInformationTypes.Add(new EntryInformationType { Name = "QQ群", Icon = "qq" });
        await db.SaveChangesAsync();
    }

    [TearDown]
    public void TearDown() => keeper.Dispose();

    private AppDbContext Context() => new(options);

    [Test]
    public async Task PlayedGameReviewUsesOnlyThePreviousApprovedPublicSubmissionForTheSameRecord()
    {
        await using var db = Context();
        var entry = new Entry { Id = 42, Name = "唯一名称", DisplayName = "游戏名称", BriefIntroduction = "游戏简介" };
        var game = new PlayedGame { Id = 75, Entry = entry, ApplicationUserId = AuthorId, PlayImpressions = "现在的私人感想" };
        var other = new PlayedGame { Id = 76, ApplicationUserId = AuthorId };
        var time = new DateTime(2026, 12, 10, 1, 2, 3);
        Examine Review(int id, string text, bool? passed = true) => new()
        {
            Id = id, ApplicationUserId = AuthorId, Operation = Operation.EditPlayedGameMain,
            PlayedGame = game, IsPassed = passed, ApplyTime = time.AddDays(-1), PassedTime = passed.HasValue ? time : null,
            Context = JsonConvert.SerializeObject(new { PlayImpressions = text, ShowPublicly = true })
        };
        var first = Review(1, "上次通过");
        var differentGame = Review(2, "另一条记录");
        differentGame.PlayedGame = other;
        var rejected = Review(3, "被驳回", false);
        var current = Review(4, "本次提交");
        var later = Review(5, "后来的提交");
        db.AddRange(first, differentGame, rejected, current, later);
        await db.SaveChangesAsync();
        var service = new RealRecordServices(db).Get<ExamineService>();
        var detail = new ExamineViewModel();
        Assert.That(await service.GetExamineView(detail, current), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(detail.ObjectName, Is.EqualTo("游戏名称"));
            Assert.That(detail.ObjectId, Is.EqualTo(75));
            Assert.That(detail.PlayedGameEntryId, Is.EqualTo(42));
            Assert.That(detail.BeforeModel.Texts.Single().Informations.First().DisplayValue, Is.EqualTo("上次通过"));
            Assert.That(detail.AfterModel.Texts.Single().Informations.First().DisplayValue, Is.EqualTo("本次提交"));
            Assert.That(detail.RawContent, Is.EqualTo(current.Context));
            Assert.That(JsonConvert.SerializeObject(detail), Does.Not.Contain("现在的私人感想"));
        });
        foreach (var record in new[] { first, differentGame, rejected })
        {
            var single = new ExamineViewModel();
            Assert.That(await service.GetExamineView(single, record), Is.True);
            Assert.That(single.BeforeModel.Texts, Is.Empty);
            Assert.That(single.AfterModel.Texts, Is.Not.Empty);
            if (record == differentGame) Assert.That(single.PlayedGameEntryId, Is.Null);
        }
    }

    [TestCase(true, true, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public async Task EditRecordListOnlyNamesGamesVisibleOnTheProfile(bool showGames, bool isPublic, bool hidden)
    {
        await using var db = Context();
        (await db.Users.SingleAsync(u => u.Id == AuthorId)).IsShowGameRecord = showGames;
        db.Add(new Examine
        {
            Id = 99, ApplicationUserId = AuthorId, Operation = Operation.EditPlayedGameMain, IsPassed = true,
            PlayedGame = new PlayedGame
            {
                Id = 75, ApplicationUserId = AuthorId, ShowPublicly = isPublic, IsHidden = hidden,
                Entry = new Entry { Id = 42, Name = "游戏原名", DisplayName = "游戏标题" }
            }
        });
        await db.SaveChangesAsync();

        var service = new RealRecordServices(db).Get<ExamineService>();
        var item = (await service.GetExaminesToNormalListAsync(db.Examines.Where(e => e.Id == 99), false)).Single();
        var visible = showGames && isPublic && !hidden;
        Assert.Multiple(() =>
        {
            Assert.That(item.Type, Is.EqualTo(ExaminedNormalListModelType.PlayedGame));
            Assert.That(item.RelatedId, Is.EqualTo("75"));
            Assert.That(item.RelatedName, Is.EqualTo(visible ? "游戏标题" : ""));
            Assert.That(item.PlayedGameEntryId, Is.EqualTo(visible ? 42 : (int?)null));
        });
    }

    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(true, true)]
    public async Task PendingPlayedGameOnlyComparesAgainstVisibleImpressions(bool visible, bool hidden)
    {
        await using var db = Context();
        db.Add(new PlayedGame { Id = 75, ApplicationUserId = AuthorId, ShowPublicly = visible, IsHidden = hidden,
            PlayImpressions = "已有感想", Entry = new Entry { Name = "游戏原名" } });
        await db.SaveChangesAsync();
        var detail = new ExamineViewModel();
        var pending = new Examine { PlayedGameId = 75, ApplicationUserId = AuthorId, Operation = Operation.EditPlayedGameMain,
            Context = """{"PlayImpressions":"待审感想","ShowPublicly":true}""" };
        Assert.That(await new RealRecordServices(db).Get<ExamineService>().GetExamineView(detail, pending), Is.True);
        Assert.That(detail.ObjectName, Is.EqualTo("游戏原名"));
        Assert.That(detail.AfterModel.Texts.Single().Informations.First().DisplayValue, Is.EqualTo("待审感想"));
        Assert.That(detail.BeforeModel.Texts.Count, Is.EqualTo(visible && !hidden ? 1 : 0));
        if (!visible || hidden) Assert.That(JsonConvert.SerializeObject(detail), Does.Not.Contain("已有感想"));
    }

    [TestCase(true, true, false, false)]
    [TestCase(false, true, false, false)]
    [TestCase(true, false, false, false)]
    [TestCase(true, true, true, false)]
    [TestCase(true, true, false, true)]
    public async Task PlayedGameExamineDetailRespectsVisibilityAndHiddenEntry(
        bool showGames, bool isPublic, bool gameHidden, bool entryHidden)
    {
        await using var db = Context();
        var author = await db.Users.SingleAsync(u => u.Id == AuthorId);
        author.IsShowGameRecord = showGames;
        var viewer = new ApplicationUser { Id = "other-viewer", UserName = "other-viewer" };
        var reviewer = new ApplicationUser { Id = "reviewer", UserName = "reviewer" };
        db.Users.AddRange(viewer, reviewer);
        db.Add(new Examine
        {
            Id = 199, ApplicationUserId = AuthorId, Operation = Operation.EditPlayedGameMain, IsPassed = true,
            Context = """{"PlayImpressions":"我的游玩感想","ShowPublicly":true}""",
            PlayedGame = new PlayedGame
            {
                Id = 75, ApplicationUserId = AuthorId, ShowPublicly = isPublic, IsHidden = gameHidden,
                Entry = new Entry { Id = 42, Name = "隐藏或公开词条", DisplayName = "词条标题", IsHidden = entryHidden }
            }
        });
        await db.SaveChangesAsync();

        var publiclyVisible = showGames && isPublic && !gameHidden && !entryHidden;
        var anonymous = await ApprovalServices(db, null, isAdmin: false).Get<ExaminesAPIController>().GetExamineViewAsync(199);
        var other = await ApprovalServices(db, viewer, isAdmin: false).Get<ExaminesAPIController>().GetExamineViewAsync(199);
        var self = await ApprovalServices(db, author, isAdmin: false).Get<ExaminesAPIController>().GetExamineViewAsync(199);
        var admin = await ApprovalServices(db, reviewer, isAdmin: true).Get<ExaminesAPIController>().GetExamineViewAsync(199);

        Assert.Multiple(() =>
        {
            if (publiclyVisible)
            {
                Assert.That(anonymous.Value?.PlayedGameEntryId, Is.EqualTo(42));
                Assert.That(other.Value?.PlayedGameEntryId, Is.EqualTo(42));
            }
            else
            {
                Assert.That(anonymous.Result, Is.InstanceOf<NotFoundResult>());
                Assert.That(other.Result, Is.InstanceOf<NotFoundResult>());
            }

            Assert.That(self.Value, Is.Not.Null);
            Assert.That(self.Value!.PlayedGameEntryId, Is.EqualTo(entryHidden ? (int?)null : 42));
            Assert.That(self.Value.ObjectName, Is.EqualTo(entryHidden ? "游玩记录" : "词条标题"));

            Assert.That(admin.Value, Is.Not.Null);
            Assert.That(admin.Value!.PlayedGameEntryId, Is.EqualTo(42));
            Assert.That(admin.Value.ObjectName, Is.EqualTo("词条标题"));
        });
    }

    private sealed class NoCaseDb(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Lottery>().Property(e => e.Name).UseCollation("NOCASE");
            modelBuilder.Entity<Entry>().Property(e => e.Name).UseCollation("NOCASE");
            modelBuilder.Entity<Tag>().Property(e => e.Name).UseCollation("NOCASE");
        }
    }

    private static async Task<AppDbContext> OpenNoCaseDbAsync()
    {
        var db = new NoCaseDb(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = AuthorId, UserName = "review-editor" });
        await db.SaveChangesAsync();
        return db;
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task DirectEditAndApprovalMaintainBothPeripheryDirections(bool approve)
    {
        long firstId, secondId;
        await using (var seed = Context())
        {
            var first = new Periphery { Name = "first" };
            var second = new Periphery { Name = "second" };
            seed.AddRange(first, second);
            await seed.SaveChangesAsync();
            (firstId, secondId) = (first.Id, second.Id);
        }
        // A fresh request for every write ensures approval loads the incoming direction itself.
        foreach (var remove in new[] { false, false, true })
        {
            await using var db = Context();
            var actor = await db.Users.SingleAsync(u => u.Id == AuthorId);
            var data = new PeripheryRelatedPeripheries
            {
                Relevances = [new() { PeripheryId = secondId, IsDelete = remove }]
            };
            var services = ApprovalServices(db, actor);
            if (approve)
            {
                var record = new Examine { PeripheryId = firstId, ApplicationUserId = AuthorId,
                    Operation = Operation.EditPeripheryRelatedPeripheries, ApplyTime = DateTime.UtcNow,
                    Context = JsonConvert.SerializeObject(data) };
                db.Examines.Add(record);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                var result = await services.Get<ExaminesAPIController>().ProcAsync(new()
                {
                    Id = record.Id, IsPassed = true
                });
                Assert.That(result.Value?.Successful, Is.True, result.Value?.Error);
            }
            else
            {
                var target = await db.Peripheries
                    .Include(p => p.PeripheryRelationFromPeripheryNavigation).ThenInclude(r => r.ToPeripheryNavigation)
                    .Include(p => p.PeripheryRelationToPeripheryNavigation).SingleAsync(p => p.Id == firstId);
                await services.Get<EditRecordService>().SaveAndApplyEditRecord(target, actor, data,
                    Operation.EditPeripheryRelatedPeripheries, "regression");
            }
            await using var verify = Context();
            var edges = await verify.PeripheryRelations.Where(r => r.FromPeriphery != null && r.ToPeriphery != null).ToListAsync();
            Assert.That(edges.Select(r => (r.FromPeriphery, r.ToPeriphery)),
                Is.EquivalentTo(remove ? Array.Empty<(long?, long?)>() : new (long?, long?)[] { (firstId, secondId), (secondId, firstId) }));
            Assert.That(await verify.Examines.AllAsync(e => e.IsPassed == true), Is.True);
        }
    }

    [TestCase(EntityState.Added, false)]
    [TestCase(EntityState.Deleted, false)]
    [TestCase(EntityState.Modified, false)]
    [TestCase(EntityState.Modified, true)]
    public async Task SymmetricPeripheryBoundaryStillRejectsUnrelatedRows(EntityState state, bool transferTarget)
    {
        await using var db = Context();
        var root = new Periphery { Name = "root" };
        var other = new Periphery { Name = "other" };
        var third = new Periphery { Name = "third" };
        db.AddRange(root, other, third);
        await db.SaveChangesAsync();
        var relation = new PeripheryRelation { FromPeripheryNavigation = other, ToPeripheryNavigation = third };
        if (state != EntityState.Added)
        {
            db.PeripheryRelations.Add(relation);
            await db.SaveChangesAsync();
        }
        using var boundary = new EditWriteBoundary(db, root, Operation.EditPeripheryRelatedPeripheries, new PeripheryRelatedPeripheries());
        if (state == EntityState.Added) db.PeripheryRelations.Add(relation);
        else if (state == EntityState.Deleted) db.PeripheryRelations.Remove(relation);
        else if (transferTarget) relation.ToPeripheryNavigation = root;
        else relation.FromPeripheryNavigation = root;
        Assert.That(async () => await db.SaveChangesAsync(), Throws.InvalidOperationException);
    }

    [Test]
    public async Task HistoryKeepsEmptyPictureSlotsUntilTheFirstUpload()
    {
        await using var db = Context();
        var entry = new Entry { Name = "picture-history", Type = EntryType.Game };
        db.Entries.Add(entry);
        await db.SaveChangesAsync();
        var upload = Record(entry, Operation.EstablishMain, new ExamineMain
        {
            Items =
            [
                new() { Key = "Name", Value = entry.Name },
                new() { Key = "MainPicture", Value = "https://image.cngal.org/cover.png" },
                new() { Key = "Thumbnail", Value = "https://image.cngal.org/avatar.png" }
            ]
        }, 0);
        db.Examines.Add(upload);
        await db.SaveChangesAsync();

        var overrides = new Dictionary<Type, object>();
        var services = new RealRecordServices(db, overrides);
        overrides[typeof(IAppHelper)] = services.Get<AppHelper>();
        var ordinary = await services.Get<EntryService>().GetEntryIndexViewModelAsync(entry);
        var history = services.Get<RecordHistoryService>();
        var comparison = await history.CompareAsync<EntryIndexViewModel>(upload, 0);
        var frame = (await history.GetFrameAsync(upload))!;
        Assert.Multiple(() =>
        {
            Assert.That(ordinary.MainPicture, Does.EndWith("/default/app.png"));
            Assert.That(ordinary.Thumbnail, Does.EndWith("/default/user.png"));
            Assert.That(comparison.Before.MainPicture, Is.Null.Or.Empty);
            Assert.That(comparison.Before.Thumbnail, Is.Null.Or.Empty);
            Assert.That(frame.Before.Pictures, Is.Empty);
            Assert.That(frame.After.Pictures.Select(p => p.Url),
                Is.EquivalentTo(new[] { "https://image.cngal.org/cover.png", "https://image.cngal.org/avatar.png" }));
        });
    }

    [TestCase(false, 2, true)]
    [TestCase(true, 2, true)]
    [TestCase(false, 0, false)]
    [TestCase(true, 0, false)]
    public async Task BookingHistoryRetainsConfigurationAfterRelease(bool prepareFrames, int lotteryId, bool notify)
    {
        await using var db = Context();
        var entry = new Entry { Name = "booking-history", PubulishTime = new DateTime(2000, 1, 1),
            Booking = new Booking { BookingCount = 999, LotteryId = 1, Open = false } };
        db.Entries.Add(entry);
        await db.SaveChangesAsync();
        var main = Record(entry, Operation.EstablishMain, new ExamineMain { Items = [new() { Key = "Name", Value = entry.Name }] }, 0);
        var initial = new EntryAddInfor
        {
            Releases = [new() { Name = "official", Type = GameReleaseType.Official, Time = entry.PubulishTime }]
        };
        initial.Booking.MainInfor = [new() { Key = "LotteryId", Value = "1" }, new() { Key = "Open", Value = "false" },
            new() { Key = "IsNeedNotification", Value = (!notify).ToString() }];
        initial.Booking.Goals = [new() { Name = "goal", Target = 100 }];
        var change = new EntryAddInfor();
        change.Booking.MainInfor = [new() { Key = "LotteryId", Value = lotteryId.ToString() },
            new() { Key = "IsNeedNotification", Value = notify.ToString() }];
        change.Booking.Goals = [new() { Name = "goal", Target = 200 }];
        var before = Record(entry, Operation.EstablishAddInfor, initial, 1);
        var after = Record(entry, Operation.EstablishAddInfor, change, 2);
        db.Examines.AddRange(main, before, after);
        await db.SaveChangesAsync();
        var services = new RealRecordServices(db);
        var history = services.Get<RecordHistoryService>();
        var comparison = await history.CompareAsync<EntryIndexViewModel>(after, before.Id);
        Assert.That(comparison.Success, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(comparison.Before.Booking, Is.Null);
            Assert.That(comparison.After.Booking, Is.Null);
            Assert.That(comparison.After.BookingHistory.LotteryId, Is.EqualTo(lotteryId));
            Assert.That(comparison.After.BookingHistory.IsNeedNotification, Is.EqualTo(notify));
            Assert.That(comparison.After.BookingHistory.Goals.Single().Target, Is.EqualTo(200));
            Assert.That(JsonConvert.SerializeObject(comparison.After.BookingHistory), Does.Not.Contain("BookingCount"));
        });
        if (prepareFrames) await history.PrepareFramesAsync([after]);
        var frame = (await history.GetFrameAsync(after))!;
        var diff = RecordDiffBuilder.Build(ExaminePreviewMapper.FromPreData(frame.Before), ExaminePreviewMapper.FromPreData(frame.After));
        foreach (var label in new[] { "关联抽奖", "上线后通知用户", "goal" })
            Assert.That(diff.Items.Single(i => i.Item.Label == label).Change, Is.EqualTo(RecordChangeKind.Modified), label);
        var ordinary = await services.Get<CnGalWebSite.APIServer.Application.Entries.EntryService>().GetEntryIndexViewModelAsync(entry);
        Assert.That(ordinary.BookingHistory, Is.Null, "Ordinary entry responses must not contain historical configuration");
    }

    [TestCase(Operation.EstablishMainPage, null)]
    [TestCase(Operation.EstablishMainPage, false)]
    [TestCase(Operation.EstablishMainPage, true)]
    [TestCase(Operation.EditArticleMainPage, null)]
    [TestCase(Operation.EditArticleMainPage, false)]
    [TestCase(Operation.EditArticleMainPage, true)]
    [TestCase(Operation.EditVideoMainPage, null)]
    [TestCase(Operation.EditVideoMainPage, false)]
    [TestCase(Operation.EditVideoMainPage, true)]
    public async Task RawMainPageUsesOriginalSourcesForPendingRejectedAndApprovedRecords(Operation operation, bool? passed)
    {
        const string beforeText = "<del>原有删除线</del><br>\r\n&amp; 旧<script>before()</script>";
        const string afterText = "<del>原有删除线</del><br>\n&amp; 新<script>after()</script>";
        await using var db = Context();
        var liveText = passed == true ? afterText : beforeText;
        object target = operation switch
        {
            Operation.EditArticleMainPage => new Article { Name = "raw-article", MainPage = liveText },
            Operation.EditVideoMainPage => new Video { Name = "raw-video", MainPage = liveText },
            _ => new Entry { Name = "raw-entry", MainPage = liveText }
        };
        db.Add(target);
        await db.SaveChangesAsync();
        Examine PageRecord(string text, int offset, bool? approved) => new()
        {
            EntryId = (target as Entry)?.Id, ArticleId = (target as Article)?.Id, VideoId = (target as Video)?.Id,
            ApplicationUserId = AuthorId, Operation = operation, Context = text, IsPassed = approved,
            ApplyTime = DateTime.UtcNow.AddMinutes(offset), PassedTime = approved == true ? DateTime.UtcNow.AddMinutes(offset) : null
        };
        var first = PageRecord(beforeText, -2, true);
        var current = PageRecord(afterText, -1, passed);
        db.Examines.AddRange(first, current);
        await db.SaveChangesAsync();
        var model = new ExamineViewModel();
        Assert.That(await new RealRecordServices(db).Get<ExamineService>().GetExamineView(model, current), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(model.RawBeforeContent, Is.EqualTo(beforeText));
            Assert.That(model.RawContent, Is.EqualTo(afterText));
            Assert.That(db.ChangeTracker.HasChanges(), Is.False);
            Assert.That(target.GetType().GetProperty("MainPage")!.GetValue(target), Is.EqualTo(liveText));
        });
    }

    [TestCase(Operation.EstablishMain, null, "类型", "游戏")]
    [TestCase(Operation.EstablishMain, false, "类型", "游戏")]
    [TestCase(Operation.EstablishMain, true, "类型", "游戏")]
    [TestCase(Operation.EditArticleMain, null, "类型", "感想")]
    [TestCase(Operation.EditArticleMain, false, "类型", "感想")]
    [TestCase(Operation.EditArticleMain, true, "类型", "感想")]
    [TestCase(Operation.EditVideoMain, null, "版权", "原创")]
    [TestCase(Operation.EditVideoMain, false, "版权", "原创")]
    [TestCase(Operation.EditVideoMain, true, "版权", "原创")]
    [TestCase(Operation.EditPeripheryMain, null, "类型", "其他周边类型")]
    [TestCase(Operation.EditPeripheryMain, false, "类型", "其他周边类型")]
    [TestCase(Operation.EditPeripheryMain, true, "类型", "其他周边类型")]
    public async Task CreationExamineShowsDefaultEnumAsAddedAcrossPendingRejectedAndApprovedStates(
        Operation operation, bool? passed, string enumLabel, string enumValue)
    {
        await using var db = Context();
        // 即使 Context 中未包含默认枚举（兼容既有历史记录），创建差异也必须展示该枚举。
        var payload = JsonConvert.SerializeObject(new ExamineMain
        {
            Items = [new() { Key = "Name", Value = "测试创建" }, new() { Key = "DisplayName", Value = "测试创建" }]
        });
        var now = new DateTime(2026, 12, 15, 10, 0, 0);
        Examine record;
        switch (operation)
        {
            case Operation.EstablishMain:
            {
                var entity = passed == true ? new Entry { Name = "测试创建", DisplayName = "测试创建" } : new Entry();
                db.Entries.Add(entity);
                await db.SaveChangesAsync();
                record = new Examine { EntryId = entity.Id, ApplicationUserId = AuthorId, Operation = operation, Context = payload, IsPassed = passed, ApplyTime = now, PassedTime = passed == true ? now : null };
                break;
            }
            case Operation.EditArticleMain:
            {
                var entity = passed == true ? new Article { Name = "测试创建", DisplayName = "测试创建" } : new Article();
                db.Articles.Add(entity);
                await db.SaveChangesAsync();
                record = new Examine { ArticleId = entity.Id, ApplicationUserId = AuthorId, Operation = operation, Context = payload, IsPassed = passed, ApplyTime = now, PassedTime = passed == true ? now : null };
                break;
            }
            case Operation.EditVideoMain:
            {
                var entity = passed == true ? new Video { Name = "测试创建", DisplayName = "测试创建" } : new Video();
                db.Videos.Add(entity);
                await db.SaveChangesAsync();
                record = new Examine { VideoId = entity.Id, ApplicationUserId = AuthorId, Operation = operation, Context = payload, IsPassed = passed, ApplyTime = now, PassedTime = passed == true ? now : null };
                break;
            }
            default:
            {
                var entity = passed == true ? new Periphery { Name = "测试创建", DisplayName = "测试创建" } : new Periphery();
                db.Peripheries.Add(entity);
                await db.SaveChangesAsync();
                record = new Examine { PeripheryId = entity.Id, ApplicationUserId = AuthorId, Operation = operation, Context = payload, IsPassed = passed, ApplyTime = now, PassedTime = passed == true ? now : null };
                break;
            }
        }

        db.Examines.Add(record);
        await db.SaveChangesAsync();

        var model = new ExamineViewModel();
        var services = new RealRecordServices(db);
        Assert.That(await services.Get<ExamineService>().GetExamineView(model, record), Is.True);

        var diff = RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(model.BeforeModel),
            ExaminePreviewMapper.FromPreData(model.AfterModel));

        Assert.Multiple(() =>
        {
            var enumItem = diff.Items.Single(i => i.Item.Label == enumLabel);
            Assert.That(enumItem.Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(enumItem.After?.DisplayValue, Is.EqualTo(enumValue));
            Assert.That(db.ChangeTracker.HasChanges(), Is.False);
        });
    }

    [Test]
    public async Task SubsequentEditDoesNotShowUnchangedDefaultEnumInPendingOrApprovedDiff()
    {
        await using var db = Context();
        var entry = new Entry { Name = "已创建词条", DisplayName = "已创建词条", BriefIntroduction = "旧简介", Type = EntryType.Game };
        db.Entries.Add(entry);
        await db.SaveChangesAsync();

        var first = Record(entry, Operation.EstablishMain, new ExamineMain
        {
            Items = [new() { Key = "Name", Value = "已创建词条" }, new() { Key = "DisplayName", Value = "已创建词条" }, new() { Key = "BriefIntroduction", Value = "旧简介" }]
        }, 0);
        var pendingEdit = new Examine
        {
            EntryId = entry.Id,
            ApplicationUserId = AuthorId,
            Operation = Operation.EstablishMain,
            Context = JsonConvert.SerializeObject(new ExamineMain { Items = [new() { Key = "BriefIntroduction", Value = "新简介" }] }),
            IsPassed = null,
            ApplyTime = new DateTime(2020, 1, 1).AddMinutes(1)
        };
        db.Examines.AddRange(first, pendingEdit);
        await db.SaveChangesAsync();

        var services = new RealRecordServices(db);
        var pendingModel = new ExamineViewModel();
        Assert.That(await services.Get<ExamineService>().GetExamineView(pendingModel, pendingEdit), Is.True);
        var pendingDiff = RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(pendingModel.BeforeModel),
            ExaminePreviewMapper.FromPreData(pendingModel.AfterModel));

        Assert.Multiple(() =>
        {
            Assert.That(pendingDiff.Items.Where(i => i.Changed).Select(i => i.Item.Label), Is.EqualTo(new[] { "简介" }));
            Assert.That(pendingDiff.Items.Single(i => i.Item.Label == "类型").Change, Is.EqualTo(RecordChangeKind.Unchanged));
        });
    }

    [TestCase(null, "显示名称")]
    [TestCase("   ", "显示名称")]
    [TestCase("唯一名称", null)]
    [TestCase("唯一名称", "   ")]
    public async Task EstablishEntryRejectsMissingRequiredMainFieldsWithoutPersistingRecords(string? name, string? displayName)
    {
        await using var db = Context();
        var actor = await db.Users.SingleAsync(u => u.Id == AuthorId);
        var controller = ApprovalServices(db, actor).Get<EntriesAPIController>();
        var model = new EstablishEntryViewModel
        {
            Main = new EditMainViewModel
            {
                Name = name,
                DisplayName = displayName,
                Type = EntryType.Game,
                Template = EntryStyleTemplate.None
            }
        };

        var response = await controller.EstablishEntryAsync(model);
        var entryCount = await db.Entries.CountAsync();
        var examineCount = await db.Examines.CountAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.Value, Is.Not.Null);
            Assert.That(response.Value!.Successful, Is.False);
            Assert.That(entryCount, Is.Zero);
            Assert.That(examineCount, Is.Zero);
        });
    }

    private static Examine Record(Entry entry, Operation operation, object data, int offset) => new()
    {
        EntryId = entry.Id, ApplicationUserId = AuthorId, Operation = operation,
        Context = JsonConvert.SerializeObject(data), IsPassed = true,
        ApplyTime = new DateTime(2020, 1, 1).AddMinutes(offset), PassedTime = new DateTime(2020, 1, 1).AddMinutes(offset)
    };

    [Test]
    public async Task FreshGameCanBeDisplayedWithoutOptionalInformationTypes()
    {
        await using var db = Context();
        await db.EntryInformationTypes.ExecuteDeleteAsync();
        var game = new Entry { Type = EntryType.Game, Name = "本地游戏", DisplayName = "本地游戏" };
        db.Entries.Add(game);
        await db.SaveChangesAsync();
        var view = await new RealRecordServices(db).Get<EntryService>().GetEntryIndexViewModelAsync(game);
        Assert.That(view.Name, Is.EqualTo("本地游戏"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CreateAndRenameCheckTheTrimmedUniqueName(bool create)
    {
        await using var db = Context();
        var existing = new Entry { Name = "待改名游戏" };
        db.Entries.AddRange(existing, new Entry { Name = "游戏 A" });
        await db.SaveChangesAsync();
        var controller = ApprovalServices(db, await db.Users.SingleAsync(u => u.Id == AuthorId)).Get<EntriesAPIController>();
        var main = new EditMainViewModel { Id = create ? 0 : existing.Id, Name = "　游戏 A\t", DisplayName = "游戏" };
        var response = create
            ? await controller.EstablishEntryAsync(new EstablishEntryViewModel { Main = main })
            : await controller.EditMainAsync(main);
        Assert.That(response.Value?.Error, Is.EqualTo("该词条的名称与其他词条重复"));
        Assert.That(await db.Examines.AnyAsync(), Is.False);
    }

    [Test]
    public async Task PaddedStaffAndDelimitedPublisherNamesLinkToTheExistingEntry()
    {
        await using var db = Context();
        var staff = new Entry { Name = "A B" };
        db.Entries.Add(staff);
        await db.SaveChangesAsync();
        var model = new EditAddInforViewModel
        {
            Type = EntryType.Game, Publisher = " ， A B 、\tA B, ",
            Staffs = [new() { Name = "　A B\t", PositionOfficial = "编剧" }]
        };
        var game = new Entry();
        Assert.That((await EntryEditNames.PrepareAsync(model, db.Entries.Select(e => e.Name))).Successful, Is.True);
        await new RealRecordServices(db).Get<EntryService>().SetDataFromEditAddInforViewModelAsync(game, model, 0);
        Assert.That(game.EntryStaffFromEntryNavigation.Select(s => s.ToEntry), Is.EqualTo(new[] { staff.Id, staff.Id }));
        Assert.That(game.EntryStaffFromEntryNavigation.All(s => s.Name == null), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task UnchangedLinksKeepTheirPaddedTargets(bool hasTrimmedTwin)
    {
        await using var db = Context();
        await AssertPaddedLinksAsync(db, hasTrimmedTwin, " A");
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task NoCaseLinksKeepTheirPaddedTargets(bool hasTrimmedTwin)
    {
        await using var db = await OpenNoCaseDbAsync();
        await AssertPaddedLinksAsync(db, hasTrimmedTwin, " a");
    }

    private static async Task AssertPaddedLinksAsync(AppDbContext db, bool hasTrimmedTwin, string submitted)
    {
        if (hasTrimmedTwin)
        {
            db.AddRange(new Entry { Name = "A" }, new Tag { Name = "A" });
            await db.SaveChangesAsync();
        }
        var staff = new Entry { Name = " A", DisplayName = " A", Type = EntryType.Staff };
        var tag = new Tag { Name = " A" };
        var game = new Entry { Name = "Game", Type = EntryType.Game, Tags = [tag], Booking = new Booking() };
        game.EntryRelationFromEntryNavigation.Add(new EntryRelation { ToEntryNavigation = staff });
        game.EntryStaffFromEntryNavigation.Add(new EntryStaff { ToEntryNavigation = staff, PositionOfficial = "编剧" });
        game.EntryStaffFromEntryNavigation.Add(new EntryStaff { ToEntryNavigation = staff,
            PositionGeneral = PositionGeneralType.Publisher, PositionOfficial = PositionGeneralType.Publisher.GetDisplayName() });
        db.Add(game);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = ApprovalServices(db, await db.Users.SingleAsync(u => u.Id == AuthorId)).Get<EntriesAPIController>();
        var relations = new EditRelevancesViewModel { Id = game.Id, staffs = [new() { DisplayName = submitted }] };
        var tags = new EditEntryTagViewModel { Id = game.Id, Tags = [new() { DisplayName = submitted }] };
        var credits = new EditAddInforViewModel { Id = game.Id, Type = EntryType.Game, Publisher = submitted,
            Staffs = [new() { Name = submitted, PositionOfficial = "编剧" }] };
        foreach (var result in new[] { await controller.EditRelevances(relations), await controller.EditTagsAsync(tags),
            await controller.EditAddInforAsync(credits) })
        {
            Assert.That(result.Value?.Successful, Is.True, result.Value?.Error);
        }
        Assert.That(await db.Examines.AnyAsync(), Is.False, "Resubmitting the existing IDs should produce no diff.");
        Assert.That(await db.EntryRelations.Where(r => r.FromEntry == game.Id).Select(r => r.ToEntry).SingleAsync(), Is.EqualTo(staff.Id));
        Assert.That(await db.Entries.Where(e => e.Id == game.Id).SelectMany(e => e.Tags).Select(t => t.Id).SingleAsync(), Is.EqualTo(tag.Id));
        Assert.That(await db.EntryStaffs.Where(s => s.FromEntry == game.Id).Select(s => s.ToEntry).ToListAsync(), Is.EqualTo(new[] { staff.Id, staff.Id }));
    }

    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(false, true, true)]
    [TestCase(true, true, true)]
    public async Task BookingResolvesTheVisibleLottery(bool create, bool hasTrimmedTwin, bool paddedIsHidden)
    {
        await using var db = Context();
        await AssertBookingLotteryAsync(db, create, " 奖品", " 奖品", hasTrimmedTwin ? "奖品" : null, paddedIsHidden, paddedIsHidden);
    }

    [TestCase(false, null, false)]
    [TestCase(true, null, false)]
    [TestCase(false, "Prize", false)]
    [TestCase(true, "Prize", false)]
    [TestCase(false, "prize", true)]
    [TestCase(true, "prize", true)]
    public async Task NoCaseBookingUsesThePreferredLottery(bool create, string? twin, bool expectTwin)
    {
        await using var db = await OpenNoCaseDbAsync();
        await AssertBookingLotteryAsync(db, create, " prize", " Prize", twin, false, expectTwin);
    }

    private static async Task AssertBookingLotteryAsync(AppDbContext db, bool create, string submitted, string stored,
        string? twin, bool paddedIsHidden, bool expectTwin)
    {
        var trimmed = new Lottery { Name = twin };
        if (twin != null)
        {
            db.Lotteries.Add(trimmed);
            await db.SaveChangesAsync();
        }
        var lottery = new Lottery { Name = stored, IsHidden = paddedIsHidden };
        db.Lotteries.Add(lottery);
        await db.SaveChangesAsync();

        int expectedId = (int)(expectTwin ? trimmed.Id : lottery.Id);
        var controller = ApprovalServices(db, await db.Users.SingleAsync(u => u.Id == AuthorId)).Get<EntriesAPIController>();
        var info = new EditAddInforViewModel { Type = EntryType.Game, Booking = new() { LotteryName = submitted } };
        int entryId;
        if (create)
        {
            var response = await controller.EstablishEntryAsync(new EstablishEntryViewModel
            {
                Main = new() { Name = "预约游戏", DisplayName = "预约游戏", Type = EntryType.Game }, AddInfor = info
            });
            Assert.That(response.Value?.Successful, Is.True, response.Value?.Error);
            entryId = int.Parse(response.Value!.Error);
        }
        else
        {
            var game = new Entry { Name = "预约游戏", Type = EntryType.Game, Booking = new() { LotteryId = expectedId } };
            db.Entries.Add(game);
            await db.SaveChangesAsync();
            info.Id = entryId = game.Id;
            db.ChangeTracker.Clear();
            var response = await controller.EditAddInforAsync(info);
            Assert.That(response.Value?.Successful, Is.True, response.Value?.Error);
            Assert.That(await db.Examines.AnyAsync(e => e.EntryId == entryId), Is.False);
        }
        Assert.That(await db.Entries.Where(e => e.Id == entryId).Select(e => e.Booking.LotteryId).SingleAsync(), Is.EqualTo(expectedId));
    }

    internal static RealRecordServices ApprovalServices(AppDbContext db, ApplicationUser? actor, bool isAdmin = true)
    {
        var helper = DispatchProxy.Create<IAppHelper, ReviewApprovalProxy>();
        ((ReviewApprovalProxy)helper).Actor = actor;
        var users = DispatchProxy.Create<IUserService, ReviewApprovalProxy>();
        ((ReviewApprovalProxy)users).IsAdmin = isAdmin;
        return new(db, new Dictionary<Type, object>
        {
            [typeof(IAppHelper)] = helper,
            [typeof(IUserService)] = users,
            [typeof(IRankService)] = DispatchProxy.Create<IRankService, ReviewApprovalProxy>()
        });
    }
}

public class ReviewApprovalProxy : DispatchProxy
{
    public ApplicationUser? Actor { get; set; }
    public bool IsAdmin { get; set; } = true;
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
    {
        "GetAPICurrentUserAsync" => Task.FromResult(Actor),
        "IsEntryLockedAsync" => Task.FromResult(false),
        "CheckCurrentUserRole" => IsAdmin,
        "GetImagePath" => args![0] as string ?? "",
        "GetJsonStringView" => args![0] as string ?? "",
        "UpdateUserIntegral" or "UpdateUserRanks" => Task.CompletedTask,
        _ => throw new InvalidOperationException("Unexpected approval dependency: " + method.Name)
    };
}
