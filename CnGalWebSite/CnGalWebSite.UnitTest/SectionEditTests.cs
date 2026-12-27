using System.Reflection;
using System.Security.Claims;
using CnGalWebSite.APIServer.Application.Favorites;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.PlayedGames;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.MainSite.Shared.Components.Features.Examine;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace CnGalWebSite.UnitTest;

public partial class SectionEditTests
{
    private AppDbContext db = null!;
    private ApplicationUser user = null!;
    private RealRecordServices services = null!;
    private const long Source = 4300000000;
    private const string Author = "member";
    private const string Other = "other";
    private static readonly DateTime Time = new(2026, 1, 2);

    [SetUp]
    public async Task Setup()
    {
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        user = new() { Id = Author, UserName = "Member" };
        db.AddRange(user, new ApplicationUser { Id = Other, UserName = "Other" },
            new Entry { Id = 42, Type = EntryType.Game, Name = "Game", DisplayName = "Game", MainPage = "Published" },
            new Entry { Id = 43, Name = "OtherEntry", Type = EntryType.Game },
            new EntryInformationType { Name = "Info", Types = [EntryType.Game] },
            new Tag { Id = 42, Name = "Tag" }, new Tag { Id = 43, Name = "OtherTag" },
            new Article { Id = 42, Name = "Article", CreateUserId = Author },
            new Video { Id = 42, Name = "Video", CreateUserId = Author },
            new Periphery { Id = 42, Name = "Product" }, new Periphery { Id = 43, Name = "OtherProduct" },
            new Examine { Id = 1, ApplicationUserId = Author, Operation = Operation.EditArticleMain, IsPassed = true, ArticleId = 42, ApplyTime = Time });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        services = Services(db, user);
    }

    internal static RealRecordServices Services(AppDbContext context, ApplicationUser actor, bool editor = false)
    {
        var helper = DispatchProxy.Create<IAppHelper, SectionProxy>();
        ((SectionProxy)helper).Actor = actor;
        var dependencies = new Dictionary<Type, object>
        {
            [typeof(IAppHelper)] = helper, [typeof(IUserService)] = DispatchProxy.Create<IUserService, SectionProxy>()
        };
        ((SectionProxy)dependencies[typeof(IUserService)]).Editor = editor;
        var resolver = new RealRecordServices(context, dependencies);
        dependencies[typeof(IFavoriteFolderService)] = resolver.Get<FavoriteFolderService>();
        dependencies[typeof(IPlayedGameService)] = resolver.Get<PlayedGameService>();
        return resolver;
    }

    [TearDown]
    public void Dispose() => db.Dispose();

    public static IEnumerable<Operation> Operations => EditLayout.All.SelectMany(l => l.Sections.Select(s => s.Operation));

    private static string Context(Operation op) => op switch
    {
        Operation.EstablishMainPage or Operation.EditArticleMainPage or Operation.EditVideoMainPage => "Rejected\r\n**body**",
        Operation.EstablishImages or Operation.EditVideoImages or Operation.EditPeripheryImages =>
            """{"Images":[{"Url":"https://image.cngal.org/Rejected.jpg"}]}""",
        Operation.EstablishAddInfor => """{"Information":[{"DisplayName":"Info","DisplayValue":"Rejected","Modifier":"基本信息"}]}""",
        Operation.EstablishAudio => """{"Audio":[{"Name":"Rejected","Url":"https://image.cngal.org/sound.mp3"}]}""",
        Operation.EstablishWebsite => """{"MainInfor":[{"Key":"Introduction","Value":"Rejected"}]}""",
        Operation.EstablishRelevances or Operation.EditVideoRelevanes or Operation.EditArticleRelevanes =>
            """{"Relevances":[{"Type":2,"DisplayName":"Rejected","Link":"https://example.org/"}]}""",
        Operation.EstablishTags => """{"Tags":[{"TagId":43}]}""",
        Operation.EditTagChildTags => """{"ChildTags":[{"TagId":43}]}""",
        Operation.EditTagChildEntries => """{"ChildEntries":[{"EntryId":43}]}""",
        Operation.EditPeripheryRelatedEntries => """{"Relevances":[{"EntryId":43}]}""",
        Operation.EditPeripheryRelatedPeripheries => """{"Relevances":[{"PeripheryId":43}]}""",
        _ => """{"Items":[{"Key":"Name","Value":"Rejected"}]}"""
    };

    private static Examine Record(EditLayout layout, Operation op, bool rejected = true) => new()
    {
        Id = rejected ? Source : Source + 1, Operation = op, ApplicationUserId = rejected ? Author : Other,
        IsPassed = rejected ? false : null, ApplyTime = Time, Context = rejected ? Context(op) : "PRIVATE",
        EntryId = layout == EditLayout.Entry ? 42 : null, TagId = layout == EditLayout.Tag ? 42 : null,
        ArticleId = layout == EditLayout.Article ? 42 : null, VideoId = layout == EditLayout.Video ? 42 : null,
        PeripheryId = layout == EditLayout.Periphery ? 42 : null
    };

    [TestCaseSource(nameof(Operations))]
    public async Task RecoverOnlySelectedOperationAndLockOnlyItsObject(Operation op)
    {
        var layout = EditLayout.All.Single(l => l.Sections.Any(s => s.Operation == op));
        db.Add(Record(layout, op));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(RecordPresentation.ReEditUrl(op, 42, Source, false, Author, Author),
            Is.EqualTo($"/{layout.Domain}/edit/42?reEditId={Source}"));
        Assert.That(RecordPresentation.ReEditUrl(op, 42, Source, false, Author, Other), Is.Null);
        async Task Verify<TEntity, T>(SectionEditController<TEntity, T> controller) where TEntity : class where T : BaseEditModel, new()
        {
            var form = (await controller.GetEditFormAsync(42, Source)).Value!;
            Assert.That(form, Is.Not.Null);
            Assert.That(form.Data.Id, Is.EqualTo(42));
            Assert.That(form.Sections.Select(s => s.Operation), Is.EquivalentTo(layout.Sections.Select(p => p.Operation)));
            Assert.That(form.Sections.All(s => s.State == EditState.Normal && s.Revision.Length > 0), Is.True);
            Assert.That(form.Warnings, Is.Empty);
            Assert.That(layout.Sections.Where(s => s.Read(form.Recovery.Parts) != null).Select(s => s.Operation), Is.EqualTo(new[] { op }));
            var restored = layout[op].Read(form.Recovery.Parts);
            Assert.That(restored.Id, Is.EqualTo(42));
            Assert.That(JsonConvert.SerializeObject(restored), Does.Contain("Rejected").Or.Contain("Other"));
            Assert.That(JsonConvert.SerializeObject(form.Data), Does.Not.Contain("Rejected"));
            Assert.That(db.ChangeTracker.Entries(), Is.Empty);
            db.Add(Record(layout, op, false));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var locked = (await controller.GetEditFormAsync(42, Source)).Value!;
            Assert.That(locked.Sections.Single(s => s.Operation == op).State, Is.EqualTo(EditState.Locked));
            Assert.That(locked.Sections.Count(s => s.State == EditState.Locked), Is.EqualTo(1));
            Assert.That(layout[op].Read(locked.Recovery.Parts), Is.Null);
            Assert.That(JsonConvert.SerializeObject(locked), Does.Not.Contain("PRIVATE"));
            var states = (await controller.GetEditFormAsync(42, Source, true)).Value!;
            Assert.That(states.Data, Is.Null);
            Assert.That(states.Sections.All(s => s.Revision == null), Is.True);
            var post = controller.GetType().GetMethods().Single(m => m.GetParameters() is [{ ParameterType: var type }] && type == layout[op].ModelType);
            var result = await (Task<ActionResult<Result>>)post.Invoke(controller, [restored])!;
            Assert.That(result.Value?.Code, Is.EqualTo("SECTION_LOCKED"));
            Assert.That(await db.Examines.CountAsync(), Is.EqualTo(3));
        }
        switch (layout.Domain)
        {
            case "entries": await Verify(services.Get<EntriesAPIController>()); break;
            case "articles": await Verify(services.Get<ArticlesAPIController>()); break;
            case "videos": await Verify(services.Get<VideoAPIController>()); break;
            case "tags": await Verify(services.Get<TagsAPIController>()); break;
            case "peripheries": await Verify(services.Get<PeripheriesAPIController>()); break;
            default: Assert.Fail(); break;
        }
    }

    [TestCaseSource(nameof(Operations))]
    public async Task PendingRoundTripCreatesNoWriteEvenAtLimit(Operation op)
    {
        var layout = EditLayout.All.Single(l => l.Sections.Any(s => s.Operation == op));
        var pending = Record(layout, op);
        pending.IsPassed = null;
        db.Add(pending);
        db.AddRange(Enumerable.Range(0, 201).Select(i => new Examine { ApplicationUserId = Author,
            Operation = Operation.UserMainPage, Context = "Other", ApplyTime = Time }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        async Task Verify<TEntity, T>(SectionEditController<TEntity, T> controller) where TEntity : class where T : BaseEditModel, new()
        {
            var form = (await controller.GetEditFormAsync(42)).Value!;
            var part = layout[op];
            var post = controller.GetType().GetMethods().Single(m => m.GetParameters() is [{ ParameterType: var type }] && type == part.ModelType);
            var result = await (Task<ActionResult<Result>>)post.Invoke(controller, [part.Get(form.Data)])!;
            Assert.That(result.Value?.Outcome, Is.EqualTo("Unchanged"), result.Value?.Error);
            var saved = await db.Examines.AsNoTracking().SingleAsync(e => e.Id == pending.Id);
            Assert.That(saved.ApplyTime, Is.EqualTo(Time));
            Assert.That(saved.Context, Is.EqualTo(pending.Context));
            Assert.That(await db.Examines.CountAsync(), Is.EqualTo(203));
        }
        switch (layout.Domain)
        {
            case "entries": await Verify(services.Get<EntriesAPIController>()); break;
            case "articles": await Verify(services.Get<ArticlesAPIController>()); break;
            case "videos": await Verify(services.Get<VideoAPIController>()); break;
            case "tags": await Verify(services.Get<TagsAPIController>()); break;
            case "peripheries": await Verify(services.Get<PeripheriesAPIController>()); break;
            default: Assert.Fail(); break;
        }
    }

    [Test]
    public async Task FirstAuthenticatedReadUsesClaimsWithoutCreatingAProfile()
    {
        var resolver = new RealRecordServices(db, new Dictionary<Type, object>
        {
            [typeof(IAppHelper)] = services.Get<AppHelper>(),
            [typeof(IPlayedGameService)] = services.Get<PlayedGameService>(),
            [typeof(IRankService)] = services.Get<RankService>()
        });
        var context = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("sub", "new"), new Claim("name", "New author"), new Claim("email", "author@example.test")], "Test"))
            }
        };
        var entries = resolver.Get<EntriesAPIController>();
        entries.ControllerContext = context;
        Assert.That((await entries.EditMainPageAsync(42)).Value?.Context, Is.EqualTo("Published"));
        Assert.That((await entries.GetEditFormAsync(42)).Value?.Data.Main.Name, Is.EqualTo("Game"));
        var games = resolver.Get<PlayedGamesAPIController>();
        games.ControllerContext = context;
        Assert.That((await games.EditGameRecordAsync(42)).Value?.GameId, Is.EqualTo(42));
        var space = resolver.Get<SpaceAPIController>();
        space.ControllerContext = context;
        Assert.That((await space.GetEditFormAsync()).Value?.Data.EditUserMain.UserName, Is.EqualTo("New author"));
        Assert.That(await db.Users.AnyAsync(u => u.Id == "new"), Is.False);
        context.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "new")]));
        Assert.That((await entries.GetEditFormAsync(42)).Result, Is.TypeOf<UnauthorizedResult>());
    }

    [Test]
    public async Task ParallelFirstWritesUseTheStoredProfileAndDoNotRetryAFailedInsert()
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", "new"), new Claim("name", "New author"), new Claim("email", "author@example.test")], "Test"))
        };
        // 另一个分区在当前请求查完账号后、写入前抢先完成初始化。
        db.SavingChanges += (_, _) =>
        {
            if (!db.ChangeTracker.Entries<ApplicationUser>().Any(e => e.State == EntityState.Added && e.Entity.Id == "new")) return;
            using var other = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(db.Database.GetDbConnection()).Options);
            other.Add(new ApplicationUser { Id = "new", UserName = "Stored name" });
            other.SaveChanges();
        };
        var profile = await services.Get<AppHelper>().GetAPICurrentUserAsync(http);
        Assert.That(profile.UserName, Is.EqualTo("Stored name"));
        Assert.That(db.ChangeTracker.HasChanges(), Is.False);
        Assert.That(await db.SaveChangesAsync(), Is.Zero);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ChangingTypeAndInformationIsIndependentOfRequestOrder(bool mainFirst)
    {
        db.Add(new EntryInformationType { Name = "Role only", Types = [EntryType.Role] });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = Services(db, user, true).Get<EntriesAPIController>();
        api.ControllerContext = new() { HttpContext = new DefaultHttpContext() };
        var form = (await api.GetEditFormAsync(42)).Value!;
        var main = form.Data.Main;
        var info = form.Data.AddInfor;
        main.Type = info.Type = EntryType.Role;
        info.Informations = [new() { Name = "Role only", Value = "new data" }];
        foreach (var saveMain in new[] { mainFirst, !mainFirst })
        {
            db.ChangeTracker.Clear();
            var op = saveMain ? Operation.EstablishMain : Operation.EstablishAddInfor;
            api.Request.Headers.IfMatch = $"\"{form.Sections.Single(s => s.Operation == op).Revision}\"";
            var result = saveMain ? await api.EditMainAsync(main) : await api.EditAddInforAsync(info);
            Assert.That(result.Value?.Outcome, Is.EqualTo("Applied"), result.Value?.Code);
        }
        var saved = await db.Entries.AsNoTracking().Include(e => e.Information).SingleAsync(e => e.Id == 42);
        Assert.That(saved.Type, Is.EqualTo(EntryType.Role));
        Assert.That(saved.Information.Single().DisplayValue, Is.EqualTo("new data"));

        // 同一版附加信息不能覆盖已落库的新值。
        db.ChangeTracker.Clear();
        api.Request.Headers.IfMatch = form.Sections.Single(s => s.Operation == Operation.EstablishAddInfor).Revision;
        info.Informations.Single().Value = "stale";
        Assert.That((await api.EditAddInforAsync(info)).Value?.Code, Is.EqualTo("SECTION_CHANGED"));
    }

    [Test]
    public async Task DeepTagTreesRoundTripWithoutExposingHiddenDescendants()
    {
        var parent = await db.Tags.SingleAsync(t => t.Id == 1);
        for (var i = 1; i <= 48; i++)
        {
            parent = new Tag { Name = $"第{i}级", ParentCodeNavigation = parent };
            db.Add(parent);
        }
        db.Add(new Tag { Name = "隐藏子标签", ParentCodeNavigation = new Tag { Name = "隐藏分类", IsHidden = true } });
        db.Add(new Tag { Name = "角色标签", ParentCodeNavigation = await db.Tags.FindAsync(2) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var api = services.Get<TagsAPIController>();
        var mvc = new JsonOptions().JsonSerializerOptions;
        var legacy = (await api.GetTagsTreeViewAsync()).Value!;
        var legacyJson = System.Text.Json.JsonSerializer.Serialize(legacy, mvc);
        var legacyTree = TagTreeModel.FromFlat(System.Text.Json.JsonSerializer.Deserialize<List<TagTreeModel>>(legacyJson, mvc)!);
        Assert.That(new EntryTagOptions(legacyTree, EntryType.Role).Names, Is.EquivalentTo(new[] { "角色标签" }));
        Assert.That(new EntryTagOptions(legacyTree, EntryType.Game).Names, Has.Count.EqualTo(14));

        var flat = (await api.GetTagsTreeViewAsync(flat: true)).Value!;
        Assert.That(flat.All(node => node.Children.Count == 0), Is.True);
        Assert.That(flat.Select(node => node.Title), Does.Not.Contain("隐藏子标签"));
        var json = System.Text.Json.JsonSerializer.Serialize(flat, mvc);
        var tree = TagTreeModel.FromFlat(System.Text.Json.JsonSerializer.Deserialize<List<TagTreeModel>>(json,
            CnGalWebSite.SDK.MainSite.Infrastructure.SdkJsonSerializerOptions.Default)!);
        var game = new EntryTagOptions(tree, EntryType.Game);
        Assert.That(game.Names, Is.EquivalentTo(Enumerable.Range(1, 48).Select(i => $"第{i}级")));
        var node = game.Root;
        for (var i = 1; i <= 48; i++)
        {
            node = node.Children.Single();
            Assert.That(node.Title, Is.EqualTo($"第{i}级"));
        }
        var valid = await services.Get<EntriesAPIController>().EditTagsAsync(new() { Id = 42, Tags = [new() { DisplayName = "第48级" }] });
        Assert.That(valid.Value?.Outcome, Is.EqualTo("Pending"), valid.Value?.Error);
    }

    [Test]
    public async Task EntryTagTreeExcludesRootsHiddenBranchesAndUnrelatedTypesAtAnyDepth()
    {
        var root = await db.Tags.SingleAsync(t => t.Id == 1);
        var parent = root;
        for (var i = 1; i <= 6; i++)
        {
            parent = new Tag { Name = $"第{i}级", ParentCodeNavigation = parent };
            db.Add(parent);
        }
        var hidden = new Tag { Name = "隐藏分类", IsHidden = true, ParentCodeNavigation = root };
        db.Add(new Tag { Name = "隐藏子标签", ParentCodeNavigation = hidden });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var tree = (await services.Get<TagsAPIController>().GetTagsTreeViewAsync()).Value!;
        var choices = new EntryTagOptions(tree, EntryType.Game);
        Assert.That(choices.Names, Is.EquivalentTo(Enumerable.Range(1, 6).Select(i => $"第{i}级")));
        Assert.That(new EntryTagOptions(tree, EntryType.Role).Names, Is.Empty);
        var api = services.Get<EntriesAPIController>();
        foreach (var invalid in new[] { "游戏", "隐藏分类", "隐藏子标签", "OtherTag", "不存在" })
        {
            var result = (await api.EditTagsAsync(new() { Id = 42, Tags = [new() { DisplayName = invalid }] })).Value!;
            Assert.That(result.Successful, Is.False, invalid);
        }
        Assert.That(await db.Examines.AnyAsync(e => e.Operation == Operation.EstablishTags), Is.False);
        var valid = await api.EditTagsAsync(new() { Id = 42, Tags = [new() { DisplayName = "　第6级 " }] });
        Assert.That(valid.Value?.Outcome, Is.EqualTo("Pending"), valid.Value?.Error);
    }

    [TestCase(EntryType.Game, 1, 2)]
    [TestCase(EntryType.Role, 2, 1)]
    [TestCase(EntryType.Staff, 3, 4)]
    [TestCase(EntryType.ProductionGroup, 4, 3)]
    public async Task NewTagsAreCheckedAgainstTheStoredEntryType(EntryType type, int allowedRoot, int otherRoot)
    {
        var entry = await db.Entries.SingleAsync(e => e.Id == 42);
        entry.Type = type;
        var matching = new Tag { Name = "适用标签", ParentCodeNavigation = await db.Tags.FindAsync(allowedRoot) };
        var other = new Tag { Name = "其他类型标签", ParentCodeNavigation = await db.Tags.FindAsync(otherRoot) };
        entry.Tags.Add(new Tag { Name = "历史错配", ParentCodeNavigation = other.ParentCodeNavigation });
        db.AddRange(matching, other);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var api = Services(db, user, true).Get<EntriesAPIController>();
        var model = (await api.EditTags(42)).Value!;
        model.Type = type == EntryType.Game ? EntryType.Role : EntryType.Game;
        model.Tags.Add(new() { DisplayName = other.Name });
        var rejected = (await api.EditTagsAsync(model)).Value!;
        Assert.That(rejected.Successful, Is.False);
        Assert.That(rejected.Error, Does.Contain(other.Name));
        Assert.That(await db.Examines.AnyAsync(e => e.Operation == Operation.EstablishTags), Is.False);

        model.Tags.Last().DisplayName = matching.Name;
        var accepted = (await api.EditTagsAsync(model)).Value!;
        Assert.That(accepted.Outcome, Is.EqualTo("Applied"), accepted.Error);
        db.ChangeTracker.Clear();
        var saved = (await api.EditTags(42)).Value!;
        Assert.That(saved.Tags.Select(t => t.DisplayName), Is.EquivalentTo(new[] { matching.Name, "历史错配" }));
        saved.Tags.RemoveAll(t => t.DisplayName == "历史错配");
        Assert.That((await api.EditTagsAsync(saved)).Value?.Outcome, Is.EqualTo("Applied"));
        Assert.That((await api.EditTags(42)).Value!.Tags.Single().DisplayName, Is.EqualTo(matching.Name));
    }

    [Test]
    public async Task CreationChecksMainTypeAndRejectsWrongTagsBeforeCreatingPlaceholder()
    {
        db.Add(new Tag { Name = "游戏标签", ParentCodeNavigation = await db.Tags.FindAsync(1) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var model = new EstablishEntryViewModel
        {
            Main = new() { Name = "新角色", DisplayName = "新角色", Type = EntryType.Role },
            Tags = new() { Type = EntryType.Game, Tags = [new() { DisplayName = "游戏标签" }] }
        };
        var result = (await api.EstablishEntryAsync(model)).Value!;
        Assert.That(result.Successful, Is.False);
        Assert.That(result.Error, Does.Contain("角色").And.Contain("游戏标签"));
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(2));

        model.Main.Type = EntryType.Game;
        var created = (await api.EstablishEntryAsync(model)).Value!;
        Assert.That(created.Successful, Is.True, created.Error);
        Assert.That(await db.Examines.CountAsync(e => e.Operation == Operation.EstablishTags), Is.EqualTo(1));
    }

    [Test]
    public async Task ResumedCreationValidatesTagsAgainstTheMainSectionInTheSameRequest()
    {
        var main = Record(EditLayout.Entry, Operation.EstablishMain);
        main.EntryId = 50;
        main.Context = """{"Name":"First","DisplayName":"Title","Type":1}""";
        db.AddRange(new Entry { Id = 50 }, main,
            new Tag { Name = "角色标签", ParentCodeNavigation = await db.Tags.FindAsync(2) },
            new Tag { Name = "游戏标签", ParentCodeNavigation = await db.Tags.FindAsync(1) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(50, main.Id)).Value!;
        Assert.That(form.Data.Tags.Type, Is.EqualTo(EntryType.Role));
        var request = new ResumeCreationRequest
        {
            GroupRevision = form.GroupRevision, Parts = form.Recovery.Parts,
            Revisions = form.Sections.ToDictionary(s => s.Operation, s => s.Revision)
        };
        request.Parts.EstablishTags = new() { Id = 50, Tags = [new() { DisplayName = "游戏标签" }] };
        var failed = (await api.ResumeCreationAsync(50, request)).Value!;
        Assert.That(failed.Error, Does.Contain("游戏标签"));
        Assert.That(await db.Examines.AnyAsync(e => e.EntryId == 50 && e.IsPassed == null), Is.False);
        request.Parts.EstablishTags.Tags.Single().DisplayName = "角色标签";
        var resumed = (await api.ResumeCreationAsync(50, request)).Value!;
        Assert.That(resumed.Successful, Is.True, resumed.Error);
        Assert.That(resumed.Outcomes[Operation.EstablishTags], Is.EqualTo("Pending"));
    }

    [Test]
    public async Task ChangingEntryTypeIsBlockedWhenTagsSectionIsLocked()
    {
        db.Add(Record(EditLayout.Entry, Operation.EstablishTags, rejected: false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var main = (await api.EditMainAsync(42)).Value!;
        main.Type = EntryType.Role;
        var result = (await api.EditMainAsync(main)).Value!;
        Assert.That(result.Successful, Is.False);
        Assert.That(result.Code, Is.EqualTo("SECTION_LOCKED"));
    }

    [Test]
    public void EntryTagOptionsHandlesNullRootsAndReusesEmptyTree()
    {
        var first = new EntryTagOptions(null, EntryType.Game);
        var second = new EntryTagOptions([], EntryType.Role);
        Assert.Multiple(() =>
        {
            Assert.That(first.Root, Is.Null);
            Assert.That(first.Names, Is.Empty);
            Assert.That(ReferenceEquals(first.Tree, second.Tree), Is.True);
        });
    }

    [Test]
    public async Task PendingMainTypeIsUsedForTagReadsAndWrites()
    {
        db.Add(new Tag { Name = "角色标签", ParentCodeNavigation = await db.Tags.FindAsync(2) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var main = (await api.EditMainAsync(42)).Value!;
        main.Type = EntryType.Role;
        Assert.That((await api.EditMainAsync(main)).Value?.Outcome, Is.EqualTo("Pending"));
        db.ChangeTracker.Clear();
        var tags = (await api.EditTags(42)).Value!;
        Assert.That(tags.Type, Is.EqualTo(EntryType.Role));
        tags.Tags.Add(new() { DisplayName = "角色标签" });
        var result = (await api.EditTagsAsync(tags)).Value!;
        Assert.That(result.Outcome, Is.EqualTo("Pending"), result.Error);
        Assert.That((await db.Entries.AsNoTracking().SingleAsync(e => e.Id == 42)).Type, Is.EqualTo(EntryType.Game));
    }

    [Test]
    public async Task UnchangedSectionsDoNotCreateEmptyBookingOrWebsite()
    {
        var api = services.Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(42)).Value!;
        Assert.That((await api.EditAddInforAsync(form.Data.AddInfor)).Value?.Outcome, Is.EqualTo("Unchanged"));
        Assert.That((await api.EditWebsiteAsync(form.Data.Website)).Value?.Outcome, Is.EqualTo("Unchanged"));
        Assert.That(await db.Set<Booking>().AnyAsync(), Is.False);
        Assert.That(await db.Set<EntryWebsite>().AnyAsync(), Is.False);
    }

    [Test]
    public async Task DirectEditorResumesRejectedRoleWithVoiceActor()
    {
        var main = Record(EditLayout.Entry, Operation.EstablishMain);
        main.EntryId = 50;
        main.Context = """{"Name":"First","DisplayName":"Title","Type":1}""";
        db.AddRange(new Entry { Id = 50 }, main,
            new ApplicationUser { Id = new AutomationUsersOptions().ExamineAdminId, UserName = "Automation" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = Services(db, user, true).Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(50, main.Id)).Value!;
        var parts = form.Recovery.Parts;
        foreach (var part in EditLayout.Entry.Sections)
            if (part.Read(parts) == null) part.Write(parts, part.Get(form.Data));
        parts.EstablishAddInfor.CV = "OtherEntry";
        var result = (await api.ResumeCreationAsync(50, new ResumeCreationRequest
        {
            GroupRevision = form.GroupRevision, Parts = parts,
            Revisions = form.Sections.ToDictionary(s => s.Operation, s => s.Revision)
        })).Value!;
        Assert.That(result.Successful, Is.True, result.Code);
        var saved = await db.Entries.AsNoTracking().Include(e => e.EntryStaffFromEntryNavigation)
            .Include(e => e.EntryRelationFromEntryNavigation).SingleAsync(e => e.Id == 50);
        Assert.That(saved.Type, Is.EqualTo(EntryType.Role));
        Assert.That(saved.EntryStaffFromEntryNavigation.Single().PositionGeneral, Is.EqualTo(PositionGeneralType.CV));
        Assert.That(saved.EntryRelationFromEntryNavigation.Single().ToEntry, Is.EqualTo(43));
    }

    [Test]
    public async Task DirectSaveSupersedesOnlyTheAuthorsPendingSection()
    {
        var pending = Record(EditLayout.Entry, Operation.EstablishMainPage);
        pending.IsPassed = null;
        var other = Record(EditLayout.Entry, Operation.EstablishMain, false);
        other.ApplicationUserId = Author;
        other.Context = Context(other.Operation);
        db.AddRange(pending, other);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = Services(db, user, true).Get<EntriesAPIController>();
        var result = await api.EditMainPageAsync(new EditMainPageViewModel { Id = 42, Context = "Applied", Note = "updated note" });
        Assert.That(result.Value?.Outcome, Is.EqualTo("Applied"));
        db.ChangeTracker.Clear();
        Assert.That((await api.EditMainPageAsync(42)).Value?.Context, Is.EqualTo("Applied"));
        var form = (await api.GetEditFormAsync(42)).Value!;
        Assert.That(form.Data.MainPage.Context, Is.EqualTo("Applied"));
        Assert.That(form.Data.Main.Name, Is.EqualTo("Rejected"));
        var record = await db.Examines.SingleAsync(e => e.EntryId == 42 && e.Operation == Operation.EstablishMainPage);
        Assert.That(record.Id, Is.EqualTo(pending.Id));
        Assert.That(record.IsPassed, Is.True);
        Assert.That(record.PassedTime, Is.Not.Null);
        Assert.That(record.PassedAdminName, Is.EqualTo(user.UserName));
        Assert.That(record.Context, Is.EqualTo("Applied"));
        Assert.That(record.Note, Is.EqualTo("updated note"));
    }

    [Test]
    public async Task RejectedClearOfMarkdownRestoresAnEmptyBody()
    {
        var api = services.Get<EntriesAPIController>();
        var result = await api.EditMainPageAsync(new EditMainPageViewModel { Id = 42, Context = null });
        Assert.That(result.Value?.Outcome, Is.EqualTo("Pending"));
        var row = await db.Examines.SingleAsync(e => e.EntryId == 42);
        Assert.That(row.Context, Is.Null);
        row.IsPassed = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var form = (await api.GetEditFormAsync(42, row.Id)).Value!;
        Assert.That(form.Data.MainPage.Context, Is.EqualTo("Published"));
        Assert.That(form.Warnings, Is.Empty);
        Assert.That(form.Recovery.Parts.EstablishMainPage, Is.Not.Null);
        Assert.That(form.Recovery.Parts.EstablishMainPage.Context, Is.Null.Or.Empty);
    }

    [Test]
    public async Task PrivateImpressionOnlyUpdatesEditTimeOnActualChanges()
    {
        db.Add(new PlayedGame { Id = 75, EntryId = 42, ApplicationUserId = Author, LastEditTime = Time,
            PlayImpressions = "old", ShowPublicly = false, ScoreTime = Time });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<PlayedGamesAPIController>();
        var model = (await api.EditGameRecordAsync(42)).Value!;
        Assert.That((await api.EditGameRecordAsync(model)).Value?.Outcome, Is.EqualTo("Unchanged"));
        Assert.That((await db.Set<PlayedGame>().AsNoTracking().SingleAsync()).LastEditTime, Is.EqualTo(Time));
        model.PlayImpressions = "new";
        Assert.That((await api.EditGameRecordAsync(model)).Value?.Successful, Is.True);
        var saved = await db.Set<PlayedGame>().AsNoTracking().SingleAsync();
        Assert.That(saved.PlayImpressions, Is.EqualTo("new"));
        Assert.That(saved.LastEditTime, Is.GreaterThan(Time));
        Assert.That(saved.ScoreTime, Is.EqualTo(Time));
    }

    [Test]
    public async Task AnonymousAndOtherEditorsCannotRecoverAuthorContent()
    {
        db.Add(Record(EditLayout.Entry, Operation.EstablishMainPage));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var admin = Services(db, new ApplicationUser { Id = Other }, editor: true).Get<EntriesAPIController>();
        Assert.That((await admin.GetEditFormAsync(42, Source)).Result, Is.TypeOf<NotFoundResult>());
        var anonymous = Services(db, null!).Get<EntriesAPIController>();
        Assert.That((await anonymous.GetEditFormAsync(42, Source)).Result, Is.TypeOf<UnauthorizedResult>());
        Assert.That(db.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task DirectEditorAppliesOnlyChangedContentAndKeepsRejectedRecord()
    {
        var source = Record(EditLayout.Entry, Operation.EstablishMainPage);
        source.Note = "original";
        source.Comments = "review";
        db.Add(source);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var editor = Services(db, user, editor: true).Get<EntriesAPIController>();
        var form = (await editor.GetEditFormAsync(42, Source)).Value!;
        var body = form.Recovery.Parts.EstablishMainPage;
        body.Note = "resubmitted";
        var result = (await editor.EditMainPageAsync(body)).Value!;
        Assert.That(result.Outcome, Is.EqualTo("Applied"), result.Error);
        Assert.That((await db.Entries.AsNoTracking().SingleAsync(e => e.Id == 42)).MainPage, Is.EqualTo(source.Context));
        Assert.That((await editor.EditMainPageAsync(body)).Value?.Outcome, Is.EqualTo("Unchanged"));
        var rows = await db.Examines.AsNoTracking().Where(e => e.EntryId == 42).ToListAsync();
        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(rows.Single(e => e.IsPassed == true).Note, Is.EqualTo(body.Note));
        var before = rows.Single(e => e.IsPassed == false);
        Assert.That((before.Id, before.Note, before.Comments, before.ApplyTime),
            Is.EqualTo((Source, "original", "review", Time)));
    }

    [Test]
    public async Task OnlyAdminsMayEditPublishedHiddenArticlesAndHiddenDraftsStayBlocked()
    {
        await db.Articles.Where(x => x.Id == 42).ExecuteUpdateAsync(update => update.SetProperty(x => x.IsHidden, true));
        db.Add(new Article { Id = 90, CreateUserId = Author, IsHidden = true });
        var source = Record(EditLayout.Article, Operation.EditArticleMain);
        source.ArticleId = 90;
        db.Add(source);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var author = services.Get<ArticlesAPIController>();
        var admin = Services(db, user, editor: true).Get<ArticlesAPIController>();
        Assert.That((await author.GetEditFormAsync(42)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That((await author.EditMainPageAsync(new DataModel.ViewModel.Articles.EditArticleMainPageViewModel { Id = 42, Context = "blocked" })).Value?.Code, Is.EqualTo("EDIT_FORBIDDEN"));
        Assert.That((await admin.GetEditFormAsync(90, Source)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That((await admin.GetEditFormAsync(42)).Value, Is.Not.Null);
        var saved = (await admin.EditMainPageAsync(new DataModel.ViewModel.Articles.EditArticleMainPageViewModel { Id = 42, Context = "fixed" })).Value!;
        Assert.That(saved.Successful, Is.True, saved.Error);
        var article = await db.Articles.AsNoTracking().SingleAsync(x => x.Id == 42);
        Assert.That((article.IsHidden, article.MainPage), Is.EqualTo((true, "fixed")));
    }

    [Test]
    public async Task RestrictedArticlesAndOtherCreatorsPlaceholdersStayPrivate()
    {
        var source = Record(EditLayout.Article, Operation.EditArticleMain);
        source.ArticleId = 90;
        db.AddRange(new Article { Id = 90, CreateUserId = Other }, source);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That((await services.Get<ArticlesAPIController>().GetEditFormAsync(90, Source)).Result, Is.TypeOf<NotFoundResult>());
        var other = Services(db, new ApplicationUser { Id = Other }).Get<ArticlesAPIController>();
        Assert.That((await other.GetEditFormAsync(42)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That((await other.EditMainPageAsync(new DataModel.ViewModel.Articles.EditArticleMainPageViewModel
            { Id = 42, Context = "blocked" })).Value?.Code, Is.EqualTo("EDIT_FORBIDDEN"));
    }

    [TestCase("author")]
    [TestCase("object")]
    [TestCase("operation")]
    [TestCase("passed")]
    [TestCase("pending")]
    [TestCase("ambiguous")]
    public async Task RejectsInapplicableSource(string mistake)
    {
        var record = Record(EditLayout.Entry, Operation.EstablishMainPage);
        switch (mistake)
        {
            case "author": record.ApplicationUserId = Other; break;
            case "object": record.EntryId = 43; break;
            case "operation": record.Operation = Operation.EditVideoMainPage; break;
            case "passed": record.IsPassed = true; break;
            case "pending": record.IsPassed = null; break;
            case "ambiguous": record.TagId = 42; break;
        }
        db.Add(record);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var result = await services.Get<EntriesAPIController>().GetEditFormAsync(42, Source);
        Assert.That(result.Value, Is.Null);
        Assert.That(result.Result, Is.TypeOf<NotFoundResult>().Or.TypeOf<ConflictObjectResult>());
        Assert.That(db.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task MainFieldChangesAreNotMergedAcrossPendingAndRejectedRecords()
    {
        var rejected = Record(EditLayout.Entry, Operation.EstablishMain);
        var pending = Record(EditLayout.Entry, Operation.EstablishMain, false);
        pending.ApplicationUserId = Author;
        pending.Context = """{"Items":[{"Key":"MainPicture","Value":"new.jpg"}]}""";
        db.AddRange(rejected, pending);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(42, Source)).Value!;
        Assert.That(form.Data.Main.MainPicture, Is.EqualTo("new.jpg"));
        Assert.That(form.Recovery.Parts.EstablishMain.MainPicture, Is.Null.Or.Empty);
        Assert.That(form.Recovery.Parts.EstablishMain.Name, Is.EqualTo("Rejected"));
        var saved = await api.EditMainAsync(form.Recovery.Parts.EstablishMain);
        Assert.That(saved.Value?.Outcome, Is.EqualTo("Pending"));
        var updated = await db.Examines.AsNoTracking().SingleAsync(e => e.Id == pending.Id);
        Assert.That(updated.Context, Does.Contain("Rejected").And.Not.Contain("new.jpg"));
    }

    [Test]
    public async Task PendingAndRejectedAreSeparateAndOnlyPendingIsUpdated()
    {
        var rejected = Record(EditLayout.Entry, Operation.EstablishMainPage);
        var pending = Record(EditLayout.Entry, Operation.EstablishMainPage, false);
        pending.ApplicationUserId = Author;
        pending.Context = "Pending";
        db.AddRange(rejected, pending);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        api.ControllerContext = new() { HttpContext = new DefaultHttpContext() };
        var form = (await api.GetEditFormAsync(42, Source)).Value!;
        var value = form.Recovery.Parts.EstablishMainPage;
        Assert.That(form.Data.MainPage.Context, Is.EqualTo("Pending"));
        Assert.That(value.Context, Is.EqualTo(rejected.Context));
        api.Request.Headers.IfMatch = "\"stale\"";
        Assert.That((await api.EditMainPageAsync(form.Data.MainPage)).Value?.Outcome, Is.EqualTo("Unchanged"));
        Assert.That((await db.Examines.AsNoTracking().SingleAsync(e => e.Id == pending.Id)).ApplyTime, Is.EqualTo(Time));
        Assert.That((await api.EditMainPageAsync(value)).Value?.Code, Is.EqualTo("SECTION_CHANGED"));
        api.Request.Headers.IfMatch = form.Sections.Single(s => s.Operation == rejected.Operation).Revision;
        Assert.That((await api.EditMainPageAsync(new EditMainPageViewModel { Id = 42, Context = "Published" })).Value?.Code,
            Is.EqualTo("PENDING_UNCHANGED"));
        Assert.That((await api.EditMainPageAsync(value)).Value?.Outcome, Is.EqualTo("Pending"));
        var rows = await db.Examines.AsNoTracking().Where(e => e.EntryId == 42).OrderBy(e => e.Id).ToListAsync();
        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(rows[0].IsPassed, Is.False);
        Assert.That(rows[0].Context, Is.EqualTo(rejected.Context));
        Assert.That(rows[1].Id, Is.EqualTo(pending.Id));
        Assert.That(rows[1].Context, Is.EqualTo(value.Context));
        Assert.That(rows[1].PrepositionExamineId, Is.Null);
    }

    [Test]
    public async Task OriginalCreationGroupCanOnlyBeResumedOnceOnItsPlaceholder()
    {
        var placeholder = new Entry { Id = 50 };
        var main = Record(EditLayout.Entry, Operation.EstablishMain);
        main.EntryId = 50;
        main.Context = """{"Items":[{"Key":"Name","Value":"First"},{"Key":"DisplayName","Value":"Title"}]}""";
        var child = Record(EditLayout.Entry, Operation.EstablishMainPage);
        child.Id++;
        child.EntryId = 50;
        child.PrepositionExamineId = main.Id;
        db.AddRange(placeholder, main, child);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        Assert.That((await api.GetEditFormAsync(50)).Result, Is.TypeOf<NotFoundResult>());
        var form = (await api.GetEditFormAsync(50, child.Id)).Value!;
        Assert.That(form.Mode, Is.EqualTo(EditMode.ResumeCreation));
        Assert.That(form.Recovery.MainRecordId, Is.EqualTo(main.Id));
        var request = new ResumeCreationRequest { GroupRevision = form.GroupRevision, Parts = form.Recovery.Parts,
            Revisions = form.Sections.ToDictionary(s => s.Operation, s => s.Revision) };
        var result = await api.ResumeCreationAsync(50, request);
        Assert.That(result.Value?.Successful, Is.True, result.Value?.Error);
        var active = await db.Examines.AsNoTracking().Where(e => e.EntryId == 50 && e.IsPassed == null).ToListAsync();
        Assert.That(active, Has.Count.EqualTo(2));
        Assert.That(active.Single(e => e.Operation == child.Operation).PrepositionExamineId,
            Is.EqualTo(active.Single(e => e.Operation == main.Operation).Id));
        Assert.That((await api.ResumeCreationAsync(50, request)).Value?.Code, Is.EqualTo("SECTION_CHANGED"));
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(3));
        Assert.That(await db.Examines.CountAsync(e => e.EntryId == 50 && e.IsPassed == false), Is.EqualTo(2));
    }

    [TestCase("{}")]
    [TestCase("not json")]
    [TestCase("""{"Tags":[{"TagId":9999}]}""")]
    public async Task MissingOrCorruptReferencesNeverReplaceCurrentContent(string context)
    {
        var source = Record(EditLayout.Entry, Operation.EstablishTags);
        source.Context = context;
        db.Add(source);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var form = (await services.Get<EntriesAPIController>().GetEditFormAsync(42, Source)).Value!;
        Assert.That(form.Recovery.Parts.EstablishTags, Is.Null);
        Assert.That(form.Warnings.Single(), Does.Contain("未恢复"));
        Assert.That(form.Data.Main.Name, Is.EqualTo("Game"));
        Assert.That(db.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task ExistingTagsAreNotDuplicatedWhenReplayingARejectedAddition()
    {
        var entry = await db.Entries.SingleAsync(e => e.Id == 42);
        entry.Tags.Add(await db.Tags.SingleAsync(t => t.Id == 43));
        db.Add(Record(EditLayout.Entry, Operation.EstablishTags));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var form = (await services.Get<EntriesAPIController>().GetEditFormAsync(42, Source)).Value!;
        Assert.That(form.Recovery.Parts.EstablishTags.Tags, Has.Count.EqualTo(1));
        Assert.That(form.Data.Tags.Tags, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task MainOnlyLegacyCreationRollsBackOnInvalidChildThenReusesActiveMain()
    {
        var main = Record(EditLayout.Entry, Operation.EstablishMain);
        main.EntryId = 50;
        main.Context = """{"Name":"First","DisplayName":"Title","Type":1}""";
        db.AddRange(new Entry { Id = 50 }, main);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(50, main.Id)).Value!;
        Assert.That(form.Recovery.Parts.EstablishMain.Type, Is.EqualTo(EntryType.Role));
        Assert.That(form.Data.AddInfor.Type, Is.EqualTo(EntryType.Role));
        var request = new ResumeCreationRequest { GroupRevision = form.GroupRevision, Parts = form.Recovery.Parts,
            Revisions = form.Sections.ToDictionary(s => s.Operation, s => s.Revision) };
        request.Parts.EstablishMainPage = new() { Id = 50, Context = new string('X', 100001) };
        Assert.That((await api.ResumeCreationAsync(50, request)).Value?.Successful, Is.False);
        Assert.That(await db.Examines.CountAsync(e => e.EntryId == 50), Is.EqualTo(1));
        request.Parts.EstablishMainPage = null!;
        Assert.That((await api.ResumeCreationAsync(50, request)).Value?.Successful, Is.True);
        db.ChangeTracker.Clear();
        var active = await db.Examines.AsNoTracking().SingleAsync(e => e.EntryId == 50 && e.IsPassed == null);
        var again = (await api.GetEditFormAsync(50, main.Id)).Value!;
        request.GroupRevision = again.GroupRevision;
        request.Revisions = again.Sections.ToDictionary(s => s.Operation, s => s.Revision);
        request.Parts.EstablishMain.Name = "Edited";
        request.Parts.EstablishMainPage = new() { Id = 50, Context = "new child" };
        var result = (await api.ResumeCreationAsync(50, request)).Value!;
        Assert.That(result.Successful, Is.True, result.Error);
        var rows = await db.Examines.AsNoTracking().Where(e => e.EntryId == 50).ToListAsync();
        Assert.That(rows, Has.Count.EqualTo(3));
        Assert.That(rows.Single(e => e.Operation == Operation.EstablishMainPage).PrepositionExamineId, Is.EqualTo(active.Id));
        Assert.That(rows.Single(e => e.Id == active.Id).Context, Does.Contain("Edited"));
        Assert.That(rows.Single(e => e.Id == main.Id).Context, Is.EqualTo(main.Context));
    }

    [TestCase(Operation.EditUserMain)]
    [TestCase(Operation.UserMainPage)]
    public async Task ProfileRestoresOnlySelectedContentAndNeverChangesDirectSettings(Operation selected)
    {
        var account = await db.Users.SingleAsync(u => u.Id == Author);
        account.Birthday = Time;
        account.SteamId = "123,,456";
        db.Add(new RankUser { ApplicationUserId = Author, Rank = new Rank { Name = "Member" }, Time = Time });
        account.IsShowGameRecord = false;
        account.MainPageContext = "Published page";
        db.AddRange(new Examine { Id = Source, ApplicationUserId = Author, Operation = selected, IsPassed = false,
                Context = selected == Operation.UserMainPage ? "**A**" : """{"UserName":"A","PersonalSignature":"Restored"}""" },
            new Examine { Id = Source + 1, ApplicationUserId = Author, Operation = Operation.UserMainPage,
                ApplyTime = Time, Context = "Page B" },
            new Examine { Id = Source + 2, ApplicationUserId = Author, Operation = Operation.EditUserMain,
                ApplyTime = Time, Context = """{"UserName":"B","PersonalSignature":"Pending"}""" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var helper = DispatchProxy.Create<IAppHelper, SectionProxy>();
        ((SectionProxy)helper).Actor = account;
        var overrides = new Dictionary<Type, object> { [typeof(IAppHelper)] = helper };
        var resolver = new RealRecordServices(db, overrides);
        overrides[typeof(IUserService)] = resolver.Get<UserService>();
        overrides[typeof(IRankService)] = resolver.Get<RankService>();
        var api = resolver.Get<SpaceAPIController>();
        var form = (await api.GetEditFormAsync(Source)).Value!;
        var profile = form.Data.EditUserMain;
        Assert.That(form.Recovery.Parts.EditUserMain?.UserName, Is.EqualTo(selected == Operation.EditUserMain ? "A" : null));
        Assert.That(form.Recovery.Parts.UserMainPage?.MainPage, Is.EqualTo(selected == Operation.UserMainPage ? "**A**" : null));
        Assert.That(profile.UserName, Is.EqualTo("B"));
        Assert.That(form.Data.UserMainPage.MainPage, Is.EqualTo("Page B"));
        Assert.That(profile.Birthday, Is.EqualTo(Time));
        Assert.That(profile.SteamIds, Is.EqualTo(new[] { "123", "456" }));
        Assert.That(profile.Ranks.Single().Name, Is.EqualTo("Member"));
        Assert.That(await db.Set<Rank>().CountAsync(), Is.EqualTo(1));
        Assert.That(profile.IsShowGameRecord, Is.False);
        Assert.That(db.ChangeTracker.Entries(), Is.Empty);
        Assert.That((await api.EditUserDataAsync(profile)).Value?.Outcome, Is.EqualTo("Unchanged"));
        Assert.That((await api.EditMainPageAsync(form.Data.UserMainPage)).Value?.Successful, Is.True);
        Assert.That(await db.Examines.CountAsync(e => e.IsPassed == null && e.ApplyTime == Time), Is.EqualTo(2));
        Assert.That((await db.Users.AsNoTracking().SingleAsync(u => u.Id == Author)).SteamId, Is.EqualTo("123,,456"));
    }

    [Test]
    public async Task FolderRecoveryPreservesFlagsAndLockSuppressesPendingAndRejectedData()
    {
        var source = new Examine { Id = Source, ApplicationUserId = Author, FavoriteFolderId = 99, IsPassed = false,
            Operation = Operation.EditFavoriteFolderMain, Context = """{"Name":"A","ShowPublicly":true}""" };
        db.AddRange(new FavoriteFolder { Id = 99, Name = "Private", ApplicationUserId = Author, ShowPublicly = false,
            IsDefault = true, IsHidden = true }, source,
            new Examine { Id = Source + 1, ApplicationUserId = Author, FavoriteFolderId = 99, ApplyTime = Time,
                Operation = source.Operation, Context = """{"Name":"B","ShowPublicly":true}""" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<FavoriteFolderAPIController>();
        var form = (await api.GetEditFormAsync(99, Source)).Value!;
        var restored = form.Recovery.Parts.EditFavoriteFolderMain;
        Assert.That(restored.Name, Is.EqualTo("A"));
        Assert.That(restored.IsDefault && restored.IsHidden, Is.True);
        Assert.That(form.Data.Name, Is.EqualTo("B"));
        Assert.That((await api.EditFavoriteFolderAsync(form.Data)).Value?.Outcome, Is.EqualTo("Unchanged"));
        db.Add(new Examine { Id = Source + 2, ApplicationUserId = Other, FavoriteFolderId = 99, Operation = source.Operation,
            Context = "SECRET" });
        await db.SaveChangesAsync();
        var locked = (await api.GetEditFormAsync(99, Source)).Value!;
        Assert.That(locked.Data.Name, Is.EqualTo("Private"));
        Assert.That(locked.Recovery.Parts.EditFavoriteFolderMain, Is.Null);
        Assert.That((await api.EditFavoriteFolderAsync(restored)).Value?.Code, Is.EqualTo("SECTION_LOCKED"));
        Assert.That((await db.Examines.AsNoTracking().SingleAsync(e => e.Id == Source + 1)).ApplyTime, Is.EqualTo(Time));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ReturningToPublishedImpressionsDoesNotReportSuccessWithAnotherVersionPending(bool publiclyVisible)
    {
        db.AddRange(new PlayedGame { Id = 75, EntryId = 42, ApplicationUserId = Author, LastEditTime = Time,
                PlayImpressions = "original", ShowPublicly = publiclyVisible },
            new Examine { Id = Source, ApplicationUserId = Author, PlayedGameId = 75, ApplyTime = Time,
                Operation = Operation.EditPlayedGameMain, Context = """{"PlayImpressions":"pending","ShowPublicly":true}""" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<PlayedGamesAPIController>();
        var model = (await api.EditGameRecordAsync(42)).Value!;
        Assert.That(model.PlayImpressions, Is.EqualTo("pending"));
        model.PlayImpressions = "original";
        model.ShowPublicly = publiclyVisible;
        var result = (await api.EditGameRecordAsync(model)).Value!;
        Assert.That(result.Successful, Is.False);
        Assert.That(result.Code, Is.EqualTo("PENDING_UNCHANGED"));
        Assert.That((await api.EditGameRecordAsync(42)).Value?.PlayImpressions, Is.EqualTo("pending"));
        Assert.That((await db.Set<PlayedGame>().AsNoTracking().SingleAsync()).LastEditTime, Is.EqualTo(Time));
    }

    [Test]
    public async Task DirectPrivateFolderEditDoesNotLeaveAnOlderPublicDraftForApproval()
    {
        db.AddRange(new FavoriteFolder { Id = 99, Name = "Original", ApplicationUserId = Author, ShowPublicly = false },
            new Examine { Id = Source, ApplicationUserId = Author, FavoriteFolderId = 99, IsPassed = false,
                Operation = Operation.EditFavoriteFolderMain, Context = """{"Name":"rejected","ShowPublicly":true}""" },
            new Examine { Id = Source + 1, ApplicationUserId = Author, FavoriteFolderId = 99, ApplyTime = Time,
                Operation = Operation.EditFavoriteFolderMain, Context = """{"Name":"pending","ShowPublicly":true}""" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<FavoriteFolderAPIController>();
        var model = (await api.GetEditFormAsync(99)).Value!.Data;
        Assert.That(model.ShowPublicly, Is.True);
        model.ShowPublicly = false;
        model.Name = "private";
        Assert.That((await api.EditFavoriteFolderAsync(model)).Value?.Outcome, Is.EqualTo("Applied"));
        var current = (await api.GetEditFormAsync(99)).Value!.Data;
        Assert.That(current.ShowPublicly, Is.False);
        Assert.That(current.Name, Is.EqualTo("private"));
        Assert.That(await db.Examines.AnyAsync(e => e.FavoriteFolderId == 99 && e.IsPassed == null), Is.False);
        Assert.That(await db.Examines.AnyAsync(e => e.Id == Source && e.IsPassed == false), Is.True);
    }

    [Test]
    public async Task PendingGameReviewDoesNotAppendScoresOrRefreshPendingRecord()
    {
        db.AddRange(new PlayedGame { Id = 75, EntryId = 42, ApplicationUserId = Author, TotalSocre = 8,
                ScoreTime = Time, LastEditTime = Time, IsHidden = true },
            new Examine { Id = Source, ApplicationUserId = Author, PlayedGameId = 75, IsPassed = false,
                Operation = Operation.EditPlayedGameMain, Context = """{"PlayImpressions":"A","ShowPublicly":true}""" },
            new Examine { Id = Source + 1, ApplicationUserId = Author, PlayedGameId = 75, ApplyTime = Time,
                Operation = Operation.EditPlayedGameMain, Context = """{"PlayImpressions":"B","ShowPublicly":true}""" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<PlayedGamesAPIController>();
        var restored = (await api.GetReEditFormAsync(Source)).Value!.Data;
        Assert.That(restored.IsHidden && restored.GameId == 42 && restored.TotalSocre == 8, Is.True);
        Assert.That(restored.PlayImpressions, Is.EqualTo("A"));
        restored.PlayImpressions = "B";
        Assert.That((await api.EditGameRecordAsync(restored)).Value?.Outcome, Is.EqualTo("Unchanged"));
        Assert.That((await db.Examines.AsNoTracking().SingleAsync(e => e.Id == Source + 1)).ApplyTime, Is.EqualTo(Time));
        Assert.That((await db.Set<PlayedGame>().AsNoTracking().SingleAsync()).LastEditTime, Is.EqualTo(Time));
    }

    [Test]
    public async Task PrivateFolderChangePersistsAndGameUsesEntryId()
    {
        db.AddRange(new FavoriteFolder { Id = 99, Name = "Private", ApplicationUserId = Author, ShowPublicly = false },
            new PlayedGame { Id = 75, EntryId = 42, ApplicationUserId = Author, TotalSocre = 8 },
            new Examine { Id = Source, ApplicationUserId = Author, PlayedGameId = 75, IsPassed = false,
                Operation = Operation.EditPlayedGameMain, Context = """{"PlayImpressions":"Draft","ShowPublicly":true}""" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var result = await services.Get<FavoriteFolderAPIController>().EditFavoriteFolderAsync(
            new DataModel.ViewModel.Favorites.EditFavoriteFolderViewModel { Id = 99, Name = "Changed", ShowPublicly = false });
        Assert.That(result.Value?.Successful, Is.True);
        Assert.That((await db.FavoriteFolders.AsNoTracking().SingleAsync()).Name, Is.EqualTo("Changed"));
        var game = (await services.Get<PlayedGamesAPIController>().GetReEditFormAsync(Source)).Value!.Data;
        Assert.That(game.GameId, Is.EqualTo(42));
        Assert.That(game.TotalSocre, Is.EqualTo(8));
        Assert.That(game.PlayImpressions, Is.EqualTo("Draft"));
        Assert.That(game.LoadSteamReview, Is.False);
    }
}

public class SectionProxy : DispatchProxy
{
    public ApplicationUser Actor { get; set; } = null!;
    public bool Editor { get; set; }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
    {
        "GetAPICurrentUserAsync" => Task.FromResult(Actor),
        "CheckCurrentUserRole" => Editor,
        "UpdateUserIntegral" or "TryAddGCoins" => Task.CompletedTask,
        "GetImagePath" => args![0] as string ?? "",
        _ => throw new InvalidOperationException(method.Name)
    };
}
