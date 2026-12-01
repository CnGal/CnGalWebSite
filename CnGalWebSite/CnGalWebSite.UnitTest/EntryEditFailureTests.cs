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
    [TestCase("EditMain", "主要信息")]
    [TestCase("EditAddInfor", "附加信息")]
    [TestCase("EditMainPage", "介绍")]
    [TestCase("EditImages", "图片")]
    [TestCase("EditRelevances", "关联内容")]
    [TestCase("EditTags", "标签")]
    [TestCase("EditAudio", "音频")]
    [TestCase("EditWebsite", "官方网站")]
    public async Task MissingSectionIdentifiesItsPathAndDoesNotReturnAPartialEditor(string action, string section)
    {
        using var fixture = new Fixture((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath == $"/api/entries/{action}/7536"
                ? Json(HttpStatusCode.NotFound, "{}") : Json(HttpStatusCode.OK, "{}")));

        var result = await fixture.Command.GetEntryEditAsync(7536);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Data, Is.Null);
            Assert.That(result.Error?.Code, Is.EqualTo("ENTRY_EDIT_QUERY_NOT_FOUND"));
            Assert.That(result.Error?.StatusCode, Is.EqualTo(404));
            Assert.That(result.Error?.Message, Does.StartWith(section + "：").And.Contain("暂时锁定"));
            Assert.That(fixture.Logger.Messages, Has.Count.EqualTo(1));
            Assert.That(fixture.Logger.Messages[0].Message, Does.Contain($"api/entries/{action}/7536"));
            Assert.That(fixture.Logger.Messages[0].Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(fixture.Logger.Messages[0].Exception, Is.Null);
        });
    }

    [TestCase(409, "{\"successful\":false,\"error\":\"图片有其他用户的修改正在审核\"}", "ENTRY_EDIT_QUERY_FAILED", "正在审核")]
    [TestCase(500, "{\"successful\":false,\"error\":\"private server details\"}", "ENTRY_EDIT_QUERY_HTTP_FAILED", "接口请求失败")]
    [TestCase(200, "null", "ENTRY_EDIT_QUERY_EMPTY_RESPONSE", "未返回编辑数据")]
    [TestCase(200, "invalid json", "ENTRY_EDIT_QUERY_INVALID_RESPONSE", "格式不兼容")]
    public async Task SectionFailuresPreserveSafeMessagesAndRejectIncompleteData(int status, string body, string code, string message)
    {
        using var fixture = new Fixture((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Contains("/EditImages/")
                ? Json((HttpStatusCode)status, body) : Json(HttpStatusCode.OK, "{}")));

        var result = await fixture.Command.GetEntryEditAsync(7536);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Data, Is.Null);
            Assert.That(result.Error?.Code, Is.EqualTo(code));
            Assert.That(result.Error?.Message, Does.StartWith("图片：").And.Contain(message).And.Not.Contain("private server details"));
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
        using var fixture = new Fixture((request, _) => Task.FromResult(Json(HttpStatusCode.OK,
            request.RequestUri!.AbsolutePath.Contains("/EditMain/") ? "{\"id\":7536,\"name\":\"Game\",\"type\":0}" : "{}")));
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
