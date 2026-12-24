using System.Reflection;
using Blazored.LocalStorage;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.MainSite.Shared.Services.Editing;
using CnGalWebSite.DataModel.ViewModel.Editing;
using System.Text.Json;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.SDK.MainSite.Models;
using System.Net;
using System.Text;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Commands;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Queries;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace CnGalWebSite.UnitTest;

public class EntryEditFailureTests
{
    private static EditFormResponse<EstablishEntryViewModel> Form()
    {
        var data = new EstablishEntryViewModel { Id = 7536, Name = "Game" };
        foreach (var section in EditLayout.Entry.Sections) section.Get(data).Id = data.Id;
        return new()
        {
            Mode = EditMode.Existing, Data = data,
            Sections = EditLayout.Entry.Sections.Select(s => new EditSectionState(s.Operation, EditState.Normal, "v1")).ToList()
        };
    }

    [TestCase("missing")]
    [TestCase("duplicate")]
    [TestCase("unknown")]
    [TestCase("wrong-id")]
    [TestCase("no-version")]
    [TestCase("no-data")]
    public async Task IncompleteContractNeverOpensEditor(string problem)
    {
        var form = Form();
        switch (problem)
        {
            case "missing": form.Sections.RemoveAt(0); break;
            case "duplicate": form.Sections[0] = form.Sections[1]; break;
            case "unknown": form.Sections[0] = form.Sections[0] with { State = EditState.None }; break;
            case "wrong-id": form.Data.Images.Id++; break;
            case "no-version": form.Sections[0] = form.Sections[0] with { Revision = null! }; break;
            case "no-data": form.Data.Images = null!; break;
        }
        using var fixture = new Fixture((_, _) => Task.FromResult(Json(HttpStatusCode.OK, JsonSerializer.Serialize(form))));
        var result = await fixture.Command.GetEntryEditAsync(7536);
        Assert.That(result.Success, Is.False);
        Assert.That(result.Data, Is.Null);
        Assert.That(fixture.Logger.Messages.Single().Message, Does.Contain("api/entries/GetEditForm/7536"));
    }

    [TestCase(404, "{}", "ENTRY_EDIT_QUERY_NOT_FOUND", "不可用")]
    [TestCase(409, "{\"successful\":false,\"error\":\"图片有其他用户的修改正在审核\"}", "ENTRY_EDIT_QUERY_FAILED", "正在审核")]
    [TestCase(500, "{\"successful\":false,\"error\":\"private server details\"}", "ENTRY_EDIT_QUERY_HTTP_FAILED", "接口请求失败")]
    [TestCase(200, "null", "ENTRY_EDIT_QUERY_EMPTY_RESPONSE", "未返回编辑数据")]
    [TestCase(200, "invalid json", "ENTRY_EDIT_QUERY_INVALID_RESPONSE", "格式不兼容")]
    public async Task SectionFailuresPreserveSafeMessagesAndRejectIncompleteData(int status, string body, string code, string message)
    {
        using var fixture = new Fixture((request, _) => Task.FromResult(
            Json((HttpStatusCode)status, body)));

        var result = await fixture.Command.GetEntryEditAsync(7536);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Data, Is.Null);
            Assert.That(result.Error?.Code, Is.EqualTo(code));
            Assert.That(result.Error?.Message, Does.Contain(message).And.Not.Contain("private server details"));
            if (status != 200 || body == "null") Assert.That(result.Error?.StatusCode, Is.EqualTo(status));
        });
    }

    [TestCase(false, "TIMEOUT", "请求超时")]
    [TestCase(true, "UNAVAILABLE", "服务暂时不可用")]
    public async Task TransientFailuresHaveActionableErrorsInCommandsAndQueries(bool circuitOpen, string suffix, string message)
    {
        using var fixture = new Fixture((_, _) => throw (circuitOpen
            ? (Exception)new BrokenCircuitException() : new TimeoutRejectedException()));
        var edit = await fixture.Command.GetEntryEditAsync(7536);
        var query = new PlayedGameQueryService(fixture.Client, fixture.Cache, NullLogger<PlayedGameQueryService>.Instance);
        var records = await query.GetUserGameRecordsAsync("member");

        Assert.Multiple(() =>
        {
            Assert.That(edit.Error?.Code, Is.EqualTo($"ENTRY_EDIT_QUERY_{suffix}"));
            Assert.That(edit.Error?.Message, Does.Contain(message));
            Assert.That(records.Error?.Code, Is.EqualTo($"USER_GAME_RECORDS_{suffix}"));
            Assert.That(records.Error?.Message, Does.Contain(message));
        });
    }

    [Test]
    public void CallerCancellationIsNotConvertedToAnEditorFailure()
    {
        using var cancellation = new CancellationTokenSource();
        using var fixture = new Fixture((_, _) =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });
        Assert.ThrowsAsync<OperationCanceledException>(() => fixture.Command.GetEntryEditAsync(7536, cancellation.Token));
        Assert.That(fixture.Logger.Messages, Is.Empty);
    }

    [Test]
    public async Task SuccessfulSectionsStillAssembleTheEditor()
    {
        using var fixture = new Fixture((_, _) => Task.FromResult(Json(HttpStatusCode.OK, JsonSerializer.Serialize(Form()))));
        var result = await fixture.Command.GetEntryEditAsync(7536);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(result.Data?.Data.Id, Is.EqualTo(7536));
            Assert.That(result.Data?.Data.Name, Is.EqualTo("Game"));
            Assert.That(result.Data?.IsCreate, Is.False);
            Assert.That(fixture.Logger.Messages, Is.Empty);
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(8)]
    public async Task OnlyEditablePartsStartRequests(int locked)
    {
        var form = Form();
        var calls = new System.Collections.Concurrent.ConcurrentBag<string>();
        for (var i = 0; i < locked; i++) form.Sections[i] = form.Sections[i] with { State = EditState.Locked };
        using var fixture = new Fixture(async (request, token) =>
        {
            calls.Add(request.RequestUri!.AbsolutePath);
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token)).RootElement;
            Assert.That(body.GetProperty("id").GetInt64(), Is.EqualTo(7536));
            Assert.That(body.TryGetProperty("reEditId", out _), Is.False);
            Assert.That(request.Headers.IfMatch.Single().Tag, Is.EqualTo("\"v1\""));
            return Json(HttpStatusCode.OK, """{"successful":true,"outcome":"Unchanged"}""");
        });
        var batch = new EditSubmission(form.Mode, null, form.Sections, form.Sections.Select(s => s.Operation).ToHashSet());
        var result = await fixture.Command.SubmitEditAsync(new() { Data = form.Data, Submission = batch });
        Assert.That(result.Success, Is.EqualTo(locked < 8), result.Error?.Message);
        Assert.That(calls, Is.EquivalentTo(EditLayout.Entry.Sections.Skip(locked).Select(p => "/api/entries/" + p.Action)));
        Assert.That(batch.Results, Has.Count.EqualTo(8 - locked));
    }

    [Test]
    public async Task CreationResubmissionOmitsLockedPartsAndSource()
    {
        var form = Form();
        form.Sections[3] = form.Sections[3] with { State = EditState.Locked };
        using var fixture = new Fixture(async (request, token) =>
        {
            Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/api/entries/ResumeCreation/7536"));
            var text = await request.Content!.ReadAsStringAsync(token);
            var body = JsonDocument.Parse(text).RootElement;
            Assert.That(text, Does.Not.Contain("reEditId").IgnoreCase.And.Not.Contain("EstablishImages"));
            Assert.That(body.GetProperty("parts").EnumerateObject().Count(), Is.EqualTo(7));
            return Json(HttpStatusCode.OK, JsonSerializer.Serialize(new Result { Successful = true,
                Outcomes = form.Sections.ToDictionary(s => s.Operation, _ => "Pending") }));
        });
        var batch = new EditSubmission(EditMode.ResumeCreation, "group", form.Sections, form.Sections.Select(s => s.Operation).ToHashSet());
        var result = await fixture.Command.SubmitEditAsync(new() { Data = form.Data, Submission = batch });
        Assert.That(result.Success, Is.True, result.Error?.Message);
        Assert.That(batch.Results, Has.Count.EqualTo(7));
    }

    [Test]
    public async Task SingleNetworkFailurePreservesSuccessfulResults()
    {
        var form = Form();
        using var fixture = new Fixture((request, _) => request.RequestUri!.AbsolutePath.EndsWith("/EditAudio")
            ? throw new TimeoutException() : Task.FromResult(Json(HttpStatusCode.OK, """{"successful":true,"outcome":"Pending"}""")));
        var batch = new EditSubmission(form.Mode, null, form.Sections, form.Sections.Select(s => s.Operation).ToHashSet());
        var result = await fixture.Command.SubmitEditAsync(new() { Data = form.Data, Submission = batch });
        Assert.That(result.Success, Is.False);
        Assert.That(batch.Results.Count(r => r.Successful), Is.EqualTo(7));
        Assert.That(batch.Results.Single(r => !r.Successful).Operation, Is.EqualTo(Operation.EstablishAudio));
    }

    private static EditFormResponse<EstablishEntryViewModel> RejectedForm(string version = "v1", bool locked = false)
    {
        var form = Form();
        form.Data.Main.Name = form.Data.Main.DisplayName = locked ? "正式稿" : "B";
        form.Sections[0] = new(Operation.EstablishMain, locked ? EditState.Locked : EditState.Preview, version);
        form.Recovery = new() { RecordId = 1003, Targets = [Operation.EstablishMain] };
        if (!locked) form.Recovery.Parts.EstablishMain = new() { Id = 7536, Name = "A", DisplayName = "A" };
        return form;
    }

    private sealed class BrowserStorage
    {
        public SectionDraft? Saved;
        public EstablishEntryViewModel? Legacy;
        public bool Fail;
        public ILocalStorageService Create()
        {
            var service = DispatchProxy.Create<ILocalStorageService, MainSiteEditorStateTests.ServiceProxy>();
            ((MainSiteEditorStateTests.ServiceProxy)service).Handler = (method, args) =>
            {
                if (method.Name == "ContainKeyAsync") return ValueTask.FromResult(Legacy != null);
                if (method.Name == "GetItemAsync" && method.GetGenericArguments()[0] == typeof(EstablishEntryViewModel))
                    return ValueTask.FromResult(Legacy);
                if (method.Name == "GetItemAsync") return ValueTask.FromResult(Saved);
                if (Fail) throw new InvalidOperationException("Storage quota");
                Saved = method.Name switch
                {
                    "SetItemAsync" => JsonSerializer.Deserialize<SectionDraft>(JsonSerializer.Serialize(args![1])),
                    "RemoveItemAsync" => null,
                    _ => throw new NotSupportedException(method.Name)
                };
                return ValueTask.CompletedTask;
            };
            return service;
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task UnownedLegacyDraftIsOnlyAvailableForManualComparisonDuringOrdinaryEditing(bool reEdit)
    {
        var storage = new BrowserStorage { Legacy = Form().Data };
        storage.Legacy.Main.Name = "old anonymous input";
        var server = RejectedForm();
        if (!reEdit) server.Recovery = null!;
        var toast = new CgToastService();
        EstablishEntryViewModel? working = null;
        await using var draft = new EditDraftController<EstablishEntryViewModel>("EntryDraft_Edit_7536_author",
            storage.Create(), toast, () => working, data => working = data);
        var editor = new SectionEditor<EstablishEntryViewModel>(EditLayout.Entry, server, "author", draft, toast,
            _ => throw new AssertionException("Unexpected read"), (_, _) => throw new AssertionException("Unexpected post"));
        await draft.InitializeAsync(async () => working = await editor.InitializeAsync());
        Assert.That(editor.HasLegacy, Is.EqualTo(!reEdit));
        Assert.That(editor.LocalComparison(Operation.EstablishMain), Is.Null);
        await editor.ReadLegacyAsync();
        if (reEdit) Assert.That(editor.LocalComparison(Operation.EstablishMain), Is.Null);
        else Assert.That(editor.LocalComparison(Operation.EstablishMain), Does.Contain("old anonymous input"));
        Assert.That(working!.Main.Name, Is.EqualTo(reEdit ? "A" : "B"));
        Assert.That(storage.Saved, Is.Null);
    }

    [Test]
    public async Task NoteOnlyDraftRequiresExplicitRestoreDuringRecoveryAndKeepsRejectedContent()
    {
        const string note = "更新标题\n补充来源";
        var storage = new BrowserStorage { Saved = new() { Owner = "author", Mode = EditMode.Existing, Note = note } };
        var toast = new CgToastService();
        EstablishEntryViewModel? working = null;
        await using var draft = new EditDraftController<EstablishEntryViewModel>("key", storage.Create(), toast,
            () => working, data => working = data);
        var editor = new SectionEditor<EstablishEntryViewModel>(EditLayout.Entry, RejectedForm(), "author", draft, toast,
            _ => Task.FromResult(RejectedForm()), (_, _) => throw new AssertionException("Unexpected post"));
        await draft.InitializeAsync(async () => working = await editor.InitializeAsync());
        Assert.That(editor.Note, Is.Null.Or.Empty);
        await editor.ContinueAsync();
        Assert.That(editor.Note, Is.EqualTo(note));
        Assert.That(editor.Recovered(Operation.EstablishMain), Is.True);
        Assert.That(working!.Main.Name, Is.EqualTo("A"));
        await draft.DiscardAsync();
        Assert.That(editor.Note, Is.Null.Or.Empty);
        Assert.That(storage.Saved, Is.Null);
    }

    [Test]
    public async Task OpeningRejectedDraftDoesNotOverwriteBrowserOrPendingVersions()
    {
        var storage = new BrowserStorage { Saved = new() { Owner = "author",
            Revisions = { [Operation.EstablishMain] = "v1" },
            Parts = new() { EstablishMain = new() { Id = 7536, Name = "C", DisplayName = "C" } } } };
        var server = RejectedForm();
        var toast = new CgToastService();
        EstablishEntryViewModel? working = null;
        await using var draft = new EditDraftController<EstablishEntryViewModel>("ReEdit_author_entries_7536_1003",
            storage.Create(), toast, () => working, data => working = data);
        var editor = new SectionEditor<EstablishEntryViewModel>(EditLayout.Entry, server, "author", draft, toast,
            _ => Task.FromResult(RejectedForm()), (_, _) => throw new AssertionException("No writes on open"));
        await draft.InitializeAsync(async () => working = await editor.InitializeAsync());
        Assert.That(working!.Main.Name, Is.EqualTo("A"));
        await editor.RefreshAsync();
        Assert.That(storage.Saved!.Parts.EstablishMain.Name, Is.EqualTo("C"));
        Assert.That(server.Data.Main.Name, Is.EqualTo("B"));
        await editor.ContinueAsync();
        Assert.That(working.Main.Name, Is.EqualTo("C"));
        working.MainPage.Context = "other input";
        await editor.UseCurrentAsync(Operation.EstablishMain);
        Assert.That(working.Main.Name, Is.EqualTo("B"));
        Assert.That(working.MainPage.Context, Is.EqualTo("other input"));
        await draft.DiscardAsync();
        Assert.That(working.Main.Name, Is.EqualTo("A"));
        Assert.That(storage.Saved, Is.Null);
    }

    [Test]
    public async Task PreflightPreservesInputAndSkipsNewLocksAndNewlyUnlockedSections()
    {
        var storage = new BrowserStorage();
        var locked = true;
        var toast = new CgToastService();
        var sent = new List<IReadOnlySet<Operation>>();
        EstablishEntryViewModel? working = null;
        await using var draft = new EditDraftController<EstablishEntryViewModel>("key", storage.Create(), toast,
            () => working, data => working = data);
        using var fixture = new Fixture((_, _) => Task.FromResult(Json(HttpStatusCode.OK, """{"successful":true,"outcome":"Unchanged"}""")));
        var editor = new SectionEditor<EstablishEntryViewModel>(EditLayout.Entry, RejectedForm(), "author", draft, toast,
            _ => Task.FromResult(RejectedForm(locked: locked)), (data, batch) =>
            {
                sent.Add(batch.Allowed);
                return fixture.Command.SubmitEditAsync(new() { Data = data, Submission = batch });
            });
        await draft.InitializeAsync(async () => working = await editor.InitializeAsync());
        working!.Main.Name = "user input";
        await draft.SubmitAsync(async () => await editor.SubmitAsync());
        Assert.That(working.Main.Name, Is.EqualTo("正式稿"));
        Assert.That(storage.Saved!.Parts.EstablishMain.Name, Is.EqualTo("user input"));
        locked = false;
        await draft.SubmitAsync(async () => await editor.SubmitAsync());
        Assert.That(sent, Has.Count.EqualTo(2));
        Assert.That(sent.All(batch => batch.Count == 7 && !batch.Contains(Operation.EstablishMain)), Is.True);
        Assert.That(working.Main.Name, Is.EqualTo("A"));
        await editor.ContinueAsync();
        Assert.That(working.Main.Name, Is.EqualTo("user input"));
    }

    [Test]
    public async Task TimeoutAndNewerVersionRequireReviewBeforeRetryAndOnlyClearSuccessfulSections()
    {
        var storage = new BrowserStorage();
        var toast = new CgToastService();
        EstablishEntryViewModel? working = null;
        await using var draft = new EditDraftController<EstablishEntryViewModel>("key", storage.Create(), toast,
            () => working, data => working = data);
        using var fixture = new Fixture((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/EditMain")
            ? throw new TimeoutException() : Task.FromResult(Json(HttpStatusCode.OK, """{"successful":true,"outcome":"Pending"}""")));
        var editor = new SectionEditor<EstablishEntryViewModel>(EditLayout.Entry, RejectedForm(), "author", draft, toast,
            _ => Task.FromResult(RejectedForm("v2")), (data, batch) =>
                fixture.Command.SubmitEditAsync(new() { Data = data, Submission = batch }));
        await draft.InitializeAsync(async () => working = await editor.InitializeAsync());
        working!.Main.Name = "local change";
        working.MainPage.Context = "confirmed";
        await draft.SubmitAsync(async () => await editor.SubmitAsync());
        Assert.That(editor.Conflict(Operation.EstablishMain), Is.True);
        Assert.That(storage.Saved!.Revisions.Keys, Is.EquivalentTo(new[] { Operation.EstablishMain }));
        Assert.That(storage.Saved.Revisions[Operation.EstablishMain], Is.EqualTo("v1"));
        Assert.That(working.Main.Name, Is.EqualTo("local change"));
        await editor.KeepInputAsync(Operation.EstablishMain);
        Assert.That(storage.Saved.Revisions[Operation.EstablishMain], Is.EqualTo("v2"));
        Assert.That(editor.Conflict(Operation.EstablishMain), Is.False);
        storage.Fail = true;
        working.Main.Name = "still in memory";
        var navigated = false;
        await draft.SaveAndLeaveAsync(() => navigated = true);
        Assert.That(navigated, Is.False);
        Assert.That(working.Main.Name, Is.EqualTo("still in memory"));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class Fixture : IDisposable
    {
        private readonly MemoryCache storage = new(new MemoryCacheOptions());
        private readonly ExamineUserCache userCache = new(NullLogger<ExamineUserCache>.Instance);
        public HttpClient Client { get; }
        public PublicDataCache Cache { get; }
        public CapturingLogger Logger { get; } = new();
        public EntryCommandService Command { get; }

        public Fixture(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        {
            Client = new HttpClient(new Handler(send)) { BaseAddress = new Uri("https://api.invalid/") };
            var user = new User();
            Cache = new PublicDataCache(storage, user);
            Command = new EntryCommandService(Client, Cache, Logger, userCache, user);
        }

        public void Dispose() { Client.Dispose(); userCache.Dispose(); storage.Dispose(); }
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }

    private sealed class User : ICurrentUserAccessor
    {
        public string? GetCurrentUserId() => "member";
    }

    private sealed class CapturingLogger : ILogger<EntryCommandService>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add((logLevel, formatter(state, exception), exception));
    }
}
