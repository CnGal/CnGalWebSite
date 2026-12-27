using System.Data.Common;
using System.Security.Claims;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CnGalWebSite.UnitTest;

public class EntryEditRecordPreviewTests
{
    [TestCase(Operation.EstablishMain)]
    [TestCase(Operation.EstablishAddInfor)]
    [TestCase(Operation.EstablishMainPage)]
    [TestCase(Operation.EstablishImages)]
    [TestCase(Operation.EstablishRelevances)]
    [TestCase(Operation.EstablishTags)]
    [TestCase(Operation.EstablishAudio)]
    [TestCase(Operation.EstablishWebsite)]
    public async Task LockedEditSectionsReturnConflictWhileMissingOrHiddenEntriesRemainNotFound(Operation operation)
    {
        await using var fixture = await Fixture.CreateAsync(useRealAppHelper: true);
        fixture.SignIn("member", "Member");
        fixture.Db.Examines.Add(new Examine
        {
            EntryId = fixture.EntryId,
            ApplicationUser = new ApplicationUser { Id = "other", UserName = "Other" },
            Operation = operation,
        });
        await fixture.Db.SaveChangesAsync();

        var response = await fixture.GetEditAsync(operation, fixture.EntryId);
        Assert.That(response, Is.TypeOf<ConflictObjectResult>());
        var failure = ((ConflictObjectResult)response!).Value as Result;
        Assert.Multiple(() =>
        {
            Assert.That(failure?.Successful, Is.False);
            Assert.That(failure?.Error, Does.Contain("正在审核"));
        });
        Assert.That(await fixture.GetEditAsync(operation, int.MaxValue), Is.TypeOf<NotFoundResult>());
        Assert.That(await fixture.GetEditAsync(operation, fixture.HiddenEntryId), Is.TypeOf<NotFoundResult>());
    }

    [TestCase(1)]
    [TestCase(40)]
    public async Task PreviewFiltersBeforeLimitingAndReadsRanksInOneQuery(int recordCount)
    {
        await using var fixture = await Fixture.CreateAsync();
        var author = new ApplicationUser { Id = "author", UserName = "Author", PhotoPath = "avatar.png" };
        var bot = new ApplicationUser { Id = "bot", UserName = "看板娘" };
        var time = new DateTime(2026, 1, 1);
        var visible = Enumerable.Range(0, recordCount)
            .Select(_ => new Examine { EntryId = fixture.EntryId, ApplicationUser = author, ApplyTime = time, IsPassed = true })
            .ToList();
        fixture.Db.Examines.AddRange(visible);
        fixture.Db.Examines.AddRange(
            new Examine { EntryId = fixture.EntryId, ApplicationUser = bot, ApplyTime = time.AddDays(2), IsPassed = true },
            new Examine { EntryId = fixture.EntryId, ApplicationUser = author, ApplyTime = time.AddDays(1) },
            new Examine { EntryId = fixture.EntryId, ApplicationUser = author, ApplyTime = time.AddDays(1), IsPassed = false });
        fixture.Db.RankUsers.AddRange(
            new RankUser { ApplicationUser = author, Rank = new Rank { Name = "Badge", Priority = 10 } },
            new RankUser { ApplicationUser = author, Rank = new Rank { Name = "Title" } },
            new RankUser { ApplicationUser = author, Rank = new Rank { Name = "编辑者" } },
            new RankUser { ApplicationUser = author, Rank = new Rank { Name = "Hidden", IsHidden = true } },
            new RankUser { ApplicationUser = author, Rank = new Rank { Name = "Private" }, IsHidden = true });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        fixture.Commands.Sql.Clear();

        var result = (await fixture.GetAsync(fixture.EntryId)).Value!;
        Assert.That(result.TotalCount, Is.EqualTo(recordCount));
        Assert.That(result.Items.Select(record => record.Id),
            Is.EqualTo(visible.Select(record => record.Id).OrderDescending().Take(8)));
        foreach (var record in result.Items)
        {
            Assert.That(record.AuthorPhoto, Is.EqualTo("avatar.png"));
            Assert.That(record.AuthorName, Is.EqualTo("Author"));
            Assert.That(record.AuthorRanks.Select(rank => rank.Name), Is.EqualTo(new[] { "Badge", "Title" }));
        }
        Assert.That(fixture.Commands.Sql, Has.Count.EqualTo(4));
        Assert.That(fixture.Commands.Sql.Count(sql => sql.Contains("\"RankUsers\"")), Is.EqualTo(1));
    }

    [Test]
    public async Task HiddenPreviewRequiresAnExistingEditorAndAnEmptyListSkipsRankQueries()
    {
        await using var fixture = await Fixture.CreateAsync();
        Assert.That((await fixture.GetAsync(fixture.HiddenEntryId)).Result, Is.TypeOf<NotFoundObjectResult>());

        fixture.SignIn("member", "Member");
        Assert.That((await fixture.GetAsync(fixture.HiddenEntryId)).Result, Is.TypeOf<NotFoundObjectResult>());
        fixture.SignIn("missing", "Editor");
        Assert.That((await fixture.GetAsync(fixture.HiddenEntryId)).Result, Is.TypeOf<NotFoundObjectResult>());

        fixture.SignIn("member", "Editor");
        fixture.Commands.Sql.Clear();
        var result = (await fixture.GetAsync(fixture.HiddenEntryId)).Value!;
        Assert.That(result.TotalCount, Is.Zero);
        Assert.That(result.Items, Is.Empty);
        Assert.That(fixture.Commands.Sql, Has.Count.EqualTo(2));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \t")]
    public async Task EntryDetailReturnsNotFoundForBlankUniqueName(string? name)
    {
        await using var fixture = await Fixture.CreateAsync();
        var entry = new Entry { Name = name, DisplayName = "Visible title" };
        fixture.Db.Entries.Add(entry);
        await fixture.Db.SaveChangesAsync();

        Assert.That((await fixture.GetDetailAsync(entry.Id)).Result, Is.TypeOf<NotFoundResult>());
    }

    [Test]
    public async Task EntryDetailUsesTheSubmittersPendingUniqueName()
    {
        await using var fixture = await Fixture.CreateAsync(useRealAppHelper: true);
        var entry = new Entry();
        fixture.Db.Entries.Add(entry);
        fixture.Db.Add(new EntryInformationType { Name = "QQ群" });
        fixture.Db.Examines.Add(new Examine
        {
            Entry = entry,
            ApplicationUserId = "member",
            Operation = Operation.EstablishMain,
            Context = """{"Items":[{"Key":"Name","Value":"Pending name"}]}""",
        });
        await fixture.Db.SaveChangesAsync();

        Assert.That((await fixture.GetDetailAsync(entry.Id)).Result, Is.TypeOf<NotFoundResult>());

        fixture.SignIn("member", "Member");
        var result = await fixture.GetDetailAsync(entry.Id);
        Assert.That(result.Value?.UniqueName, Is.EqualTo("Pending name"));
        Assert.That(await fixture.Db.Entries.Where(value => value.Id == entry.Id).Select(value => value.Name).SingleAsync(), Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GamePreviewShowsOnlySubmittersExistingAndNewCharacters(bool newGame)
    {
        await using var fixture = await Fixture.CreateAsync(useRealAppHelper: true);
        var db = fixture.Db;
        var existing = new Entry { Name = "Existing", DisplayName = "Original", Type = EntryType.Role };
        var other = new Entry { Name = "Unrelated", Type = EntryType.Game };
        db.AddRange(existing, other, new EntryInformationType { Name = "QQ群" },
            new ApplicationUser { Id = "other", UserName = "Other" });
        if (!newGame)
            db.Add(new EntryRelation { FromEntryNavigation = await db.Entries.FindAsync(fixture.EntryId),
                ToEntryNavigation = existing });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var actor = await db.Users.AsNoTracking().SingleAsync(u => u.Id == "member");
        var api = SectionEditTests.Services(db, actor).Get<EntriesAPIController>();
        var game = new GameEntryChange { Data = new() { Main = { Name = "NewGame", DisplayName = "NewGame" } } };
        if (newGame) game.Data.Relevances.Roles.Add(new() { DisplayName = "Existing" });
        else game.Data = (await api.GetEditFormAsync(fixture.EntryId)).Value!.Data;
        var profile = (await api.GetEditFormAsync(existing.Id)).Value!;
        profile.Data.Main.DisplayName = "Pending";
        profile.Data.Main.BriefIntroduction = "Updated";
        profile.Data.AddInfor.CV = "New voice";
        var request = new GameRoleSubmission
        {
            Game = game,
            Roles = [
                new() { Data = profile.Data, Revisions = profile.Sections
                    .Where(s => s.Operation is Operation.EstablishMain or Operation.EstablishAddInfor)
                    .ToDictionary(s => s.Operation, s => s.Revision) },
                new() { Data = new() { Main = { Type = EntryType.Role, Name = "Alice", DisplayName = "Alice" },
                    AddInfor = { CV = "Voice" } } }
            ]
        };
        var saved = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(saved.Successful, Is.True, saved.Error);
        db.ChangeTracker.Clear();
        fixture.SignIn("member", "Member");
        var preview = (await fixture.GetDetailAsync(saved.GameId)).Value!;
        Assert.That(preview.Roles.Select(r => r.Name), Is.EquivalentTo(new[] { "Pending", "Alice" }));
        Assert.That(preview.Roles.Single(r => r.Id == existing.Id).BriefIntroduction, Is.EqualTo("Updated"));
        Assert.That(preview.Roles.Single(r => r.Id == existing.Id).CV, Is.EqualTo("New voice"));
        Assert.That(preview.Roles.Single(r => r.Name == "Alice").CV, Is.EqualTo("Voice"));
        Assert.That((await fixture.GetDetailAsync(other.Id)).Value!.Roles, Is.Empty);
        Assert.That(await db.Entries.AsNoTracking().Where(e => e.Id == existing.Id).Select(e => e.DisplayName).SingleAsync(),
            Is.EqualTo("Original"));
        db.Examines.Add(new Examine { ApplicationUserId = "other", EntryId = existing.Id,
            Operation = Operation.EstablishMain, Context = """{"Items":[{"Key":"DisplayName","Value":"Private"}]}""" });
        await db.SaveChangesAsync();
        var locked = (await fixture.GetDetailAsync(saved.GameId)).Value!.Roles.Single(r => r.Id == existing.Id);
        Assert.That(locked.Name, Is.EqualTo("Original"));
        Assert.That(locked.CV, Is.EqualTo("New voice"));

        var alice = saved.RoleIds[1];
        var roleDetail = (await fixture.GetDetailAsync(alice)).Value!;
        var relatedGame = roleDetail.EntryRelevances.Single(r => r.Id == saved.GameId);
        Assert.That(relatedGame.Type, Is.EqualTo(EntryType.Game));
        Assert.That(relatedGame.Name, Is.EqualTo(newGame ? "NewGame" : "Visible"));
        if (newGame)
            Assert.That(await db.Entries.AsNoTracking().Where(e => e.Id == saved.GameId).Select(e => e.Name).SingleAsync(), Is.Null);

        await db.Examines.Where(e => e.EntryId == alice && e.Operation == Operation.EstablishRelevances)
            .ExecuteUpdateAsync(update => update.SetProperty(e => e.IsPassed, false));
        Assert.That((await fixture.GetDetailAsync(saved.GameId)).Value!.Roles.Select(r => r.Id),
            Is.EquivalentTo(new[] { existing.Id }));

        fixture.SignIn("other", "Member");
        var published = await fixture.GetDetailAsync(saved.GameId);
        if (newGame) Assert.That(published.Result, Is.TypeOf<NotFoundResult>());
        else
        {
            var official = published.Value!.Roles.Single();
            Assert.That(official.Name, Is.EqualTo("Original"));
        }
    }

    private sealed class Fixture(SqliteConnection connection, AppDbContext db, SqlCounter commands) : IAsyncDisposable
    {
        public AppDbContext Db => db;
        public SqlCounter Commands => commands;
        public int EntryId { get; private init; }
        public int HiddenEntryId { get; private init; }
        private EntriesAPIController Controller { get; init; } = null!;
        private IRankService Ranks { get; init; } = null!;

        public static async Task<Fixture> CreateAsync(bool useRealAppHelper = false)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var commands = new SqlCounter();
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection).AddInterceptors(commands).Options);
            try
            {
                await db.Database.EnsureCreatedAsync();
                var entry = new Entry { Name = "Visible" };
                var hidden = new Entry { Name = "Hidden", IsHidden = true };
                db.AddRange(entry, hidden, new ApplicationUser { Id = "member", UserName = "Member" });
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                commands.Sql.Clear();

                var context = new DefaultHttpContext();
                var services = new Dictionary<Type, object>
                {
                    [typeof(IHttpContextAccessor)] = new FixtureContextAccessor { HttpContext = context },
                };
                var resolvers = new RealRecordServices(db, services);
                if (useRealAppHelper)
                {
                    services[typeof(IAppHelper)] = resolvers.Get<AppHelper>();
                }

                var ranks = resolvers.Get<RankService>();
                services[typeof(IRankService)] = ranks;
                services[typeof(IUserService)] = resolvers.Get<UserService>();
                var controller = resolvers.Get<EntriesAPIController>();
                controller.ControllerContext = new ControllerContext { HttpContext = context };
                return new Fixture(connection, db, commands)
                {
                    EntryId = entry.Id, HiddenEntryId = hidden.Id, Controller = controller, Ranks = ranks,
                };
            }
            catch
            {
                await db.DisposeAsync();
                await connection.DisposeAsync();
                throw;
            }
        }

        public Task<ActionResult<EntryIndexViewModel>> GetDetailAsync(int id) => Controller.GetEntryViewAsync(id);

        public async Task<ActionResult?> GetEditAsync(Operation operation, int id) => operation switch
        {
            Operation.EstablishMain => (await Controller.EditMainAsync(id)).Result,
            Operation.EstablishAddInfor => (await Controller.EditAddInforAsync(id)).Result,
            Operation.EstablishMainPage => (await Controller.EditMainPageAsync(id)).Result,
            Operation.EstablishImages => (await Controller.EditImagesAsync(id)).Result,
            Operation.EstablishRelevances => (await Controller.EditRelevances(id)).Result,
            Operation.EstablishTags => (await Controller.EditTags(id)).Result,
            Operation.EstablishAudio => (await Controller.EditAudioAsync(id)).Result,
            Operation.EstablishWebsite => (await Controller.EditWebsiteAsync(id)).Result,
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        public Task<ActionResult<EntryEditRecordPreview>> GetAsync(int id) =>
            Controller.GetEntryEditRecordPreview(id, Ranks, new RepositoryBase<ApplicationUser, string>(db), default);

        public void SignIn(string id, string role) =>
            Controller.HttpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Role, role)], "test"));

        public async ValueTask DisposeAsync()
        {
            await db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class FixtureContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }

    private sealed class SqlCounter : DbCommandInterceptor
    {
        public List<string> Sql { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
