using System.Reflection;
using Blazored.LocalStorage;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.MainSite.Shared.Services.Editing;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.SpaceEdit;
using Microsoft.AspNetCore.Components;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.UnitTest;

public class SpaceEditNoChangeTests
{
    [TestCase("### 哇，这里什么都没有呢", "### 哇，这里什么都没有呢\n\n", false)]
    [TestCase("one\r\ntwo", "one\ntwo\n", false)]
    [TestCase(null, "", false)]
    [TestCase(null, "\n\n", false)]
    [TestCase("same", "same", false)]
    [TestCase("one\ntwo", "one  \ntwo", true)]
    [TestCase("one\ntwo", "one\n\ntwo", true)]
    [TestCase("text", "    text", true)]
    [TestCase("old", "new\n\n", true)]
    [TestCase("old", "", true)]
    public async Task MainPageOnlyCreatesRecordsForContentChanges(string? before, string? submitted, bool shouldSave)
    {
        await using var fixture = await ApiFixture.CreateAsync(before);
        var result = await fixture.Controller.EditMainPageAsync(new EditUserMainPageViewModel { MainPage = submitted! });
        Assert.Multiple(() =>
        {
            Assert.That(result.Value?.Successful, Is.True);
            Assert.That(fixture.Saved, Has.Count.EqualTo(shouldSave ? 1 : 0));
            if (shouldSave) Assert.That(fixture.Saved[0], Is.EqualTo(submitted));
            Assert.That(fixture.User.MainPageContext, Is.EqualTo(before), "Comparison must not mutate the published content.");
        });
    }

    [TestCase("pending\n\n", false)]
    [TestCase("published", true)]
    [TestCase("new", true)]
    public async Task MainPageComparesWithTheSamePendingContentReturnedByTheEditor(string submitted, bool shouldSave)
    {
        await using var fixture = await ApiFixture.CreateAsync("published");
        var pending = new Examine { ApplicationUserId = fixture.User.Id, Operation = Operation.UserMainPage, Context = "pending", Note = "original note" };
        fixture.Db.Examines.Add(pending);
        await fixture.Db.SaveChangesAsync();
        var result = await fixture.Controller.EditMainPageAsync(new EditUserMainPageViewModel { MainPage = submitted, Note = "new note" });
        Assert.Multiple(() =>
        {
            Assert.That(result.Value?.Successful, Is.True);
            Assert.That(fixture.Saved, Has.Count.EqualTo(shouldSave ? 1 : 0));
            Assert.That(pending.Context, Is.EqualTo("pending"));
            Assert.That(pending.Note, Is.EqualTo("original note"));
        });
    }

    [TestCase("unchanged", false)]
    [TestCase("newlines", false)]
    [TestCase("empty-profile", false)]
    [TestCase("note-only", false)]
    [TestCase("profile", true)]
    [TestCase("mainpage", true)]
    [TestCase("clear-mainpage", true)]
    [TestCase("draft", true)]
    public async Task SessionSkipsUnchangedSubmissionsButPreservesEditsAndDrafts(string change, bool shouldSubmit)
    {
        var initial = NewModel();
        SpaceEditViewModel? sent = null;
        var command = Proxy<ISpaceCommandService>((method, args) => method.Name switch
        {
            nameof(ISpaceCommandService.GetSpaceEditAsync) => Task.FromResult(SdkResult<SpaceEditViewModel>.Ok(initial)),
            nameof(ISpaceCommandService.SubmitEditAsync) => Capture((SpaceEditViewModel)args![0]!),
            _ => throw new NotSupportedException(method.Name)
        });
        var draft = change == "draft" ? NewModel() : null;
        if (draft is not null) draft.MainPage.MainPage = "restored draft";
        var storage = Proxy<ILocalStorageService>((method, _) => method.Name == "GetItemAsync"
            ? new ValueTask<SpaceEditViewModel?>(draft) : Activator.CreateInstance(method.ReturnType));
        var toast = new CgToastService();
        await using var session = new SpaceEditSession(command, new TestNavigation(), storage, toast);
        await session.InitializeAsync();
        session.Draft.FlushInputs = () =>
        {
            if (change == "mainpage") session.Model!.MainPage.MainPage = "new body";
            if (change == "clear-mainpage") session.Model!.MainPage.MainPage = "";
            if (change is "newlines" or "profile") session.Model!.MainPage.MainPage += "\n\n";
            return Task.CompletedTask;
        };
        if (change == "profile") session.Model!.UserData.PersonalSignature = "new signature";
        if (change == "empty-profile") session.Model!.UserData.PhotoName = "";
        if (change == "note-only") session.Model!.MainPage.Note = "note without content change";

        await session.SubmitAsync();

        Assert.That(sent is not null, Is.EqualTo(shouldSubmit));
        if (!shouldSubmit) Assert.That(toast.DrainPending().Last().Title, Is.EqualTo("没有需要保存的修改"));
        if (change == "profile") Assert.That(sent!.MainPage.MainPage, Is.EqualTo("### 哇，这里什么都没有呢"));
        if (change == "draft") Assert.That(sent!.MainPage.MainPage, Is.EqualTo("restored draft"));

        Task<SdkResult<string>> Capture(SpaceEditViewModel model)
        {
            sent = model;
            return Task.FromResult(SdkResult<string>.Ok("member"));
        }
    }

    [Test]
    public async Task SessionResubmitsOriginalProfileAfterPartialFailure()
    {
        var initial = NewModel();
        initial.UserData.CanComment = true;
        var submittedValues = new List<bool>();
        var command = Proxy<ISpaceCommandService>((method, args) => method.Name switch
        {
            nameof(ISpaceCommandService.GetSpaceEditAsync) => Task.FromResult(SdkResult<SpaceEditViewModel>.Ok(initial)),
            nameof(ISpaceCommandService.SubmitEditAsync) => Submit((SpaceEditViewModel)args![0]!),
            _ => throw new NotSupportedException(method.Name)
        });
        var storage = Proxy<ILocalStorageService>((method, _) => Activator.CreateInstance(method.ReturnType));
        var toast = new CgToastService();
        await using var session = new SpaceEditSession(command, new TestNavigation(), storage, toast);
        await session.InitializeAsync();

        session.Model!.UserData.CanComment = false;
        await session.SubmitAsync();
        Assert.That(toast.DrainPending().Last().Title, Is.EqualTo("提交失败"));

        session.Model.UserData.CanComment = true;
        await session.SubmitAsync();

        Assert.That(submittedValues, Is.EqualTo(new[] { false, true }));
        Assert.That(toast.DrainPending().Last().Title, Is.EqualTo("保存成功"));

        Task<SdkResult<string>> Submit(SpaceEditViewModel model)
        {
            // The profile request applied CanComment before the homepage request failed.
            submittedValues.Add(model.UserData.CanComment);
            return Task.FromResult(submittedValues.Count == 1
                ? SdkResult<string>.Fail("SPACE_EDIT_SUBMIT_FAILED", "保存个人主页失败")
                : SdkResult<string>.Ok("member"));
        }
    }

    private static SpaceEditViewModel NewModel() => new()
    {
        UserData = new() { Id = "member", UserName = "Member", SteamIds = [], Ranks = [new() { Name = "Member", IsShow = true }] },
        MainPage = new() { Id = "member", MainPage = "### 哇，这里什么都没有呢" }
    };

    private static T Proxy<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
    {
        var value = DispatchProxy.Create<T, MainSiteEditorStateTests.ServiceProxy>();
        ((MainSiteEditorStateTests.ServiceProxy)(object)value).Handler = handler;
        return value;
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("https://test.invalid/", "https://test.invalid/space/edit");
        protected override void NavigateToCore(string uri, bool forceLoad) => Uri = ToAbsoluteUri(uri).AbsoluteUri;
    }

    private sealed class ApiFixture(SqliteConnection connection, AppDbContext db) : IAsyncDisposable
    {
        public AppDbContext Db => db;
        public ApplicationUser User { get; private init; } = null!;
        public SpaceAPIController Controller { get; private set; } = null!;
        public List<string?> Saved { get; } = [];

        public static async Task<ApiFixture> CreateAsync(string? content)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
            await db.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { Id = "member", UserName = "Member", MainPageContext = content! };
            db.Add(user);
            await db.SaveChangesAsync();
            var fixture = new ApiFixture(connection, db) { User = user };
            var helper = Proxy<IAppHelper>((method, _) => method.Name == nameof(IAppHelper.GetAPICurrentUserAsync)
                ? Task.FromResult(user) : throw new NotSupportedException(method.Name));
            var records = Proxy<IEditRecordService>((method, args) =>
            {
                if (method.Name != nameof(IEditRecordService.SaveAndApplyEditRecord)) throw new NotSupportedException(method.Name);
                fixture.Saved.Add((string?)args![2]);
                return Task.CompletedTask;
            });
            fixture.Controller = new RealRecordServices(db, new Dictionary<Type, object>
            {
                [typeof(IAppHelper)] = helper, [typeof(IEditRecordService)] = records
            }).Get<SpaceAPIController>();
            return fixture;
        }

        public async ValueTask DisposeAsync() { await db.DisposeAsync(); await connection.DisposeAsync(); }
    }
}
