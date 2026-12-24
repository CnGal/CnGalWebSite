using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using CnGalWebSite.Core.Services;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Models.GPT;
using CnGalWebSite.Kanban.ChatGPT.Models.UserProfile;
using CnGalWebSite.Kanban.ChatGPT.Services;
using CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService;
using CnGalWebSite.Kanban.ChatGPT.Services.SelfAnalysisService;
using CnGalWebSite.Kanban.ChatGPT.Services.SensitiveWords;
using CnGalWebSite.Kanban.ChatGPT.Services.UserAnalysisService;
using CnGalWebSite.Kanban.ChatGPT.Services.UserProfileService;
using CnGalWebSite.PublicToolbox.Models;
using CnGalWebSite.PublicToolbox.PostTools;
using CnGalWebSite.TimedTask.DataReositories;
using CnGalWebSite.TimedTask.Models.DataModels;
using CnGalWebSite.TimedTask.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class ServiceRegressionTests
{
    [TestCase(HttpStatusCode.OK)]
    [TestCase(HttpStatusCode.BadRequest)]
    public async Task PostJson_UsesWebRequestDefaultsAndReadsBusinessResponses(HttpStatusCode status)
    {
        using var response = Json("""{"state":"Accepted"}""", status);
        Task<string>? requestBody = null;
        using var client = new HttpClient(new Handler(request =>
        {
            requestBody = request.Content!.ReadAsStringAsync();
            return response;
        }));
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        var result = await client.PostAndReadJsonAsync<object, Reply>("https://site.example.org/api",
            new { UserId = 42 }, options);

        Assert.That(await requestBody!, Is.EqualTo("""{"userId":42}"""));
        Assert.That(result?.State, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.Throws<ObjectDisposedException>(() => response.Content.ReadAsStream());
    }

    [Test]
    public void PostJson_ReleasesResponseWhenDeserializationFails()
    {
        using var response = Json("invalid");
        using var client = new HttpClient(new Handler(_ => response));

        Assert.ThrowsAsync<JsonException>(() => client.PostAndReadJsonAsync<int, Reply>(
            "https://site.example.org/api", 42, JsonSerializerOptions.Web));
        Assert.Throws<ObjectDisposedException>(() => response.Content.ReadAsStream());
    }

    private sealed record Reply(HttpStatusCode State);

    [Test]
    public async Task TimedTask_WaitsFromCompletionAndRunsAtTheDueTime()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new PollClock(start);
        var interval = new TimedTaskModel { Id = 1, IntervalTime = 1 };
        var daily = new TimedTaskModel
        {
            Id = 2, ExecuteType = TimedTaskExecuteType.EveryDay, EveryTime = start.UtcDateTime.AddSeconds(62)
        };
        var repository = Stub<IRepository<TimedTaskModel, int>>("GetAllListAsync",
            Task.FromResult(new List<TimedTaskModel> { interval, daily }));
        var sender = new RecordingSender(clock);
        await using var provider = new ServiceCollection()
            .AddSingleton(repository).AddSingleton<ITimedTaskService>(sender).BuildServiceProvider();
        using var worker = new BackgroundTask(provider, NullLogger<BackgroundTask>.Instance, clock);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await worker.StartAsync(timeout.Token);
        try
        {
            var next = await clock.Delays.Reader.ReadAsync(timeout.Token);
            Assert.That(sender.Sent, Is.EqualTo(new[] { 1 }));
            Assert.That(next.Due, Is.EqualTo(start.AddSeconds(62)));
            next.Tick();
            var following = await clock.Delays.Reader.ReadAsync(timeout.Token);
            Assert.That(sender.Sent, Is.EqualTo(new[] { 1, 1, 2 }));
            following.Tick();
            await clock.Delays.Reader.ReadAsync(timeout.Token);
            Assert.That(sender.Sent, Is.EqualTo(new[] { 1, 1, 2, 1 }));
        }
        finally
        {
            await worker.StopAsync(timeout.Token);
        }
    }

    private sealed class RecordingSender(PollClock clock) : ITimedTaskService
    {
        public List<int> Sent { get; } = [];

        public Task RunTimedTask(TimedTaskModel item)
        {
            Sent.Add(item.Id);
            clock.Now = clock.Now.AddSeconds(2);
            item.LastExecutedTime = clock.Now.UtcDateTime;
            return Task.CompletedTask;
        }
    }

    private sealed class PollClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public Channel<(DateTimeOffset Due, Action Tick)> Delays { get; } = Channel.CreateUnbounded<(DateTimeOffset, Action)>();
        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var due = Now + dueTime;
            var timer = new Timer(callback, state, Timeout.Infinite, Timeout.Infinite);
            Delays.Writer.TryWrite((due, () =>
            {
                Now = due;
                callback(state);
            }));
            return timer;
        }
    }

    [TestCase("0", false)]
    [TestCase("1", true)]
    [TestCase("false", false)]
    [TestCase("true", true)]
    [TestCase("\"1\"", true)]
    [TestCase("null", false)]
    [TestCase(null, false)]
    public async Task VideoImport_ReadsBilibiliInteractiveFlag(string? flag, bool expected)
    {
        var rights = flag is null ? "" : $"\"rights\":{{\"is_stein_gate\":{flag}}},";
        var json = $$"""
            {"code":0,"data":{"View":{
                "copyright":1,"title":"video","pubdate":1640000000,"duration":45,
                {{rights}}"owner":{"name":"author"}
            } } }
            """;
        using var provider = CreateServices(request =>
            Json(request.RequestUri!.AbsolutePath.EndsWith("GetBilibiliVideoInfor") ? json : "[]"));
        var service = new VideoService(provider.GetRequiredService<IHttpService>(), null!, null!, NullLogger<VideoService>.Instance);
        var video = await service.GetVideoContext(new RepostVideoModel { Url = "https://example.org/video/BVtest" }, []);

        Assert.That(video.Main.IsInteractive, Is.EqualTo(expected));
    }

    [TestCase("https://api.deepseek.com.example.org/proxy")]
    [TestCase("https://example.org/api.deepseek.com/")]
    [TestCase("https://api.deepseek.com:8443/")]
    public async Task ModelRequests_AuthenticateAllThreePathsButNotSiteRequests(string baseAddress)
    {
        var requests = new List<(Uri Url, string? Auth)>();
        using var provider = CreateServices(request =>
        {
            requests.Add((request.RequestUri!, request.Headers.Authorization?.ToString()));
            return Json("""{"choices":[{"message":{"content":"{}"}}]}""");
        }, baseAddress);

        var messages = new List<ChatCompletionMessage> { new() { Role = "user", Content = "[UserID:42] test" } };
        await provider.GetRequiredService<IChatGPTService>().SendMessages(messages);
        await provider.GetRequiredService<ISelfAnalysisService>().AnalyzeAndFuseSelfInfoAsync("test");
        await provider.GetRequiredService<IUserAnalysisService>().AnalyzeAndFuseUserInfoAsync(messages);
        await provider.GetRequiredService<IHttpService>().GetAsync<object>("https://site.example.org/api");

        var modelUrl = new Uri(baseAddress.TrimEnd('/') + "/v1/chat/completions");
        Assert.That(requests, Is.EqualTo(new (Uri, string?)[]
        {
            (modelUrl, "Bearer test-key"),
            (modelUrl, "Bearer test-key"),
            (modelUrl, "Bearer test-key"),
            (new Uri("https://site.example.org/api"), null)
        }));
    }

    [TestCase(HttpStatusCode.ServiceUnavailable, "{}", false)]
    [TestCase(HttpStatusCode.OK, "null", false)]
    [TestCase(HttpStatusCode.OK, "{\"balance_infos\":[]}", false)]
    [TestCase(HttpStatusCode.OK, "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"invalid\"}]}", false)]
    [TestCase(HttpStatusCode.OK, "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"1.01\"}]}", false)]
    [TestCase(HttpStatusCode.OK, "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"0.50\"}]}", true)]
    [TestCase(HttpStatusCode.OK, "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"1.00\"}]}", true)]
    public async Task DeepSeek_OnlyConfirmedLowBalanceStopsCompletion(HttpStatusCode status, string body, bool low)
    {
        var paths = new List<string>();
        var headers = new List<string?>();
        using var provider = CreateServices(request =>
        {
            paths.Add(request.RequestUri!.AbsolutePath);
            headers.Add(request.Headers.Authorization?.ToString());
            return request.Method == HttpMethod.Get
                ? Json(body, status)
                : Json("""{"choices":[{"message":{"content":"reply"}}]}""");
        });

        var result = await provider.GetRequiredService<IChatGPTService>().SendMessages([new() { Role = "user", Content = "test" }]);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Message, Is.EqualTo(low ? "看板娘已进入冬眠模式" : "reply"));
        Assert.That(paths, Is.EqualTo(low ? new[] { "/user/balance" } : new[] { "/user/balance", "/v1/chat/completions" }));
        Assert.That(headers, Is.All.EqualTo("Bearer test-key"));
    }

    private static ServiceProvider CreateServices(Func<HttpRequestMessage, HttpResponseMessage> send,
        string baseAddress = "https://api.deepseek.com")
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddMemoryCache();
        services.AddKanbanChatGptConfiguration();
        services.Configure<ChatGptOptions>(o =>
        {
            o.BaseAddress = baseAddress;
            o.ApiKey = "test-key";
            o.EnableFunctionCalling = false;
        });
        services.AddHttpClient(ChatGptOptions.SectionName).ConfigurePrimaryHttpMessageHandler(() => new Handler(send));
        services.AddHttpClient(string.Empty, client => client.BaseAddress = new Uri("https://site.example.org/"))
            .ConfigurePrimaryHttpMessageHandler(() => new Handler(send));
        services.AddSingleton<IHttpService, HttpService>();
        services.AddSingleton<IChatGPTService, ChatGPTService>();
        services.AddSingleton<ISelfAnalysisService, SelfAnalysisService>();
        services.AddSingleton<IUserAnalysisService, UserAnalysisService>();
        services.AddSingleton(Stub<ISensitiveWordService>());
        services.AddSingleton(Stub<IFunctionCallingService>());
        services.AddSingleton(Stub<ISelfMemoryService>(nameof(ISelfMemoryService.GetSelfMemoryAsync), Task.FromResult(new KanbanSelfMemoryModel())));
        services.AddSingleton(Stub<IUserProfileService>(nameof(IUserProfileService.GetUserProfileAsync), Task.FromResult(new UserProfileModel())));
        return services.BuildServiceProvider();
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(send(request));
    }

    private static T Stub<T>(string? method = null, object? result = null) where T : class
    {
        var service = DispatchProxy.Create<T, ServiceProxy>();
        ((ServiceProxy)(object)service).Call = name => name == method ? result : throw new NotSupportedException(name);
        return service;
    }

    public class ServiceProxy : DispatchProxy
    {
        public required Func<string, object?> Call { get; set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Call(method!.Name);
    }
}
