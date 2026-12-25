using System.Net;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.EventBus.Configuration;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using CnGalWebSite.APIServer.Application.BackgroundTasks;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.SteamInfors;
using CnGalWebSite.APIServer.Application.Tasks;
using CnGalWebSite.APIServer.Application.TimedTasks;
using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.Core.Helpers;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Lotteries;
using CnGalWebSite.EventBus.Models;
using CnGalWebSite.EventBus.Services;
using CnGalWebSite.Kanban.ChatGPT.Services.SensitiveWords;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Polly.CircuitBreaker;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class ServiceReliabilityTests
{
    [Test]
    public void LotteryExportKeepsPrizesTicketsAndWinnerReferences()
    {
        var data = new ExportLotteryDataModel
        {
            prizes = [new() { id = 1, name = "gift" }],
            tickets = [new() { id = 42, nickname = "winner" }, new() { id = 43, nickname = "other" }],
            winners = [new() { ticket = "42", prizeId = "1" }]
        };

        var json = JsonSerializer.SerializeToElement(data);
        Assert.That(json.GetProperty("prizes")[0].GetProperty("id").GetInt32(), Is.EqualTo(1));
        Assert.That(json.GetProperty("tickets").GetArrayLength(), Is.EqualTo(2));
        var winner = json.GetProperty("winners")[0];
        Assert.That(winner.GetProperty("ticket").GetString(), Is.EqualTo("42"));
        Assert.That(winner.GetProperty("prizeId").GetString(), Is.EqualTo("1"));
    }

    [Test]
    public void PurgeRetainsTheLastOutlinkAndItsPosition()
    {
        var links = new List<Outlink>
        {
            new() { Name = "home", Link = "old" },
            new() { Name = "store", Link = "store" },
            new() { Name = "home", Link = "new" }
        };
        Assert.That(links.Purge(), Is.SameAs(links));
        Assert.That(links.Select(l => l.Link), Is.EqualTo(new[] { "store", "new" }));
    }

    [Test]
    public async Task ExternalRead_CircuitBreakerIsSharedOnlyWithinAnAuthority()
    {
        var services = new ServiceCollection().AddLogging().AddApiHttpClients();
        services.PostConfigureAll<HttpStandardResilienceOptions>(o => o.Retry.Delay = TimeSpan.Zero);
        services.AddHttpClient(ApiHttpClients.ExternalRead)
            .ConfigurePrimaryHttpMessageHandler(() => new Handler(uri => new HttpResponseMessage(
                uri.Host == "feed.invalid" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)));
        await using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        using var feed = factory.CreateClient(ApiHttpClients.ExternalRead);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var unavailable = await feed.GetAsync("https://feed.invalid/items");
            Assert.That(unavailable.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        }

        using var other = factory.CreateClient(ApiHttpClients.ExternalRead);
        Assert.CatchAsync<BrokenCircuitException>(() => other.GetAsync("https://feed.invalid/other"));
        using var healthy = await other.GetAsync("https://steam.invalid/games");
        Assert.That(healthy.IsSuccessStatusCode, Is.True);
    }

    [Test]
    public async Task ExternalRead_IsolatedFailureDoesNotBlockHealthyRequests()
    {
        var services = new ServiceCollection().AddLogging().AddApiHttpClients();
        services.PostConfigureAll<HttpStandardResilienceOptions>(o => o.Retry.Delay = TimeSpan.Zero);
        var calls = 0;
        services.AddHttpClient(ApiHttpClients.ExternalRead).ConfigurePrimaryHttpMessageHandler(() =>
            new Handler(_ => new HttpResponseMessage(++calls == 4 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)));
        await using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ApiHttpClients.ExternalRead);
        for (var i = 0; i < 12; i++)
        {
            using var response = await client.GetAsync("https://feed.invalid/items");
            Assert.That(response.IsSuccessStatusCode, Is.True);
        }
        Assert.That(calls, Is.EqualTo(13));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task SteamBinding_FetchesBeforeLockAndRechecksBinding(bool concurrentChange, bool unavailable)
    {
        await using var db = await OpenDatabaseAsync();
        var user = new ApplicationUser { Id = "u", UserName = "member", SteamId = "111" };
        db.Add(user);
        await db.SaveChangesAsync();
        var transactions = new List<bool>();
        var services = new ServiceCollection().AddMemoryCache();
        services.AddHttpClient(ApiHttpClients.ExternalRead).ConfigurePrimaryHttpMessageHandler(() => new Handler(uri =>
        {
            transactions.Add(db.Database.CurrentTransaction != null);
            if (concurrentChange)
                db.Users.Where(x => x.Id == user.Id).ExecuteUpdate(setters => setters.SetProperty(x => x.SteamId, "333"));
            var body = uri.AbsolutePath.Contains("GetPlayerSummaries")
                ? """{"response":{"players":[{"personaname":"new"}]}}"""
                : unavailable ? """{"response":{}}""" : """{"response":{"game_count":0}}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }));
        await using var provider = services.BuildServiceProvider();
        var helper = DispatchProxy.Create<IAppHelper, SectionProxy>();
        ((SectionProxy)helper).Actor = user;
        var dependencies = new Dictionary<Type, object>
        {
            [typeof(IAppHelper)] = helper, [typeof(ISteamInforService)] = SteamService(db, provider),
            [typeof(IUserService)] = DispatchProxy.Create<IUserService, SectionProxy>()
        };
        var resolver = new RealRecordServices(db, dependencies);
        dependencies[typeof(IRankService)] = resolver.Get<RankService>();
        var result = (await resolver.Get<SpaceAPIController>().EditUserDataAsync(new()
        {
            UserName = user.UserName, SteamIds = [" 222 "], Birthday = new DateTime(2000, 1, 1)
        })).Value!;
        Assert.That(transactions, Is.EqualTo(unavailable ? new[] { false } : new[] { false, false }));
        var saved = await db.Users.AsNoTracking().SingleAsync(x => x.Id == user.Id);
        Assert.That(result.Successful, Is.EqualTo(!concurrentChange && !unavailable), result.Error);
        if (concurrentChange) Assert.That(result.Code, Is.EqualTo("STEAM_CHANGED"));
        Assert.That(saved.SteamId, Is.EqualTo(concurrentChange ? "333" : unavailable ? "111" : "222"));
        Assert.That(saved.Birthday.HasValue, Is.EqualTo(result.Successful));
        Assert.That(await db.Set<SteamUserInfor>().AnyAsync(x => x.SteamId == "222"), Is.EqualTo(result.Successful));
    }

    [TestCase("111", null, false)]
    [TestCase("111", """{"response":{}}""", false)]
    [TestCase("111", """{"response":{"game_count":2,"games":[{"appid":123}]}}""", false)]
    [TestCase("111", """{"response":{"game_count":2,"games":[{"appid":123},{"appid":123}]}}""", false)]
    [TestCase("111", """{"response":{"game_count":1,"games":[{}]}}""", false)]
    [TestCase("111,222", null, false)]
    [TestCase("111", """{"response":{"game_count":0}}""", true)]
    public async Task SteamSync_RemovesOwnershipOnlyOnCompleteInventory(string ids, string? response, bool success)
    {
        await using var db = await OpenDatabaseAsync();
        var user = new ApplicationUser { Id = "u", SteamId = ids, LastUpdateSteamInfoTime = DateTime.UtcNow.AddDays(-10) };
        var entry = new Entry { Name = "Game", Type = EntryType.Game };
        entry.PlayedGames.Add(new PlayedGame { ApplicationUser = user, IsInSteam = true, PlayDuration = 60 });
        db.Entries.Add(entry);
        await db.SaveChangesAsync();
        var syncTime = db.Users.AsNoTracking().Where(u => u.Id == user.Id).Select(u => u.LastUpdateSteamInfoTime);
        var before = await syncTime.SingleAsync();

        await using var provider = SteamProvider(uri => ids.Contains(',') && uri.Query.Contains("steamid=111")
            ? """{"response":{"game_count":0,"games":[]}}"""
            : response);
        var steam = SteamService(db, provider);

        Assert.That(await steam.UpdateUserSteam(user), Is.EqualTo(success));
        var recorded = await db.Set<PlayedGame>().AsNoTracking().SingleAsync(g => g.ApplicationUserId == user.Id);
        var after = await syncTime.SingleAsync();
        Assert.That(recorded.IsInSteam, Is.EqualTo(!success));
        Assert.That(recorded.PlayDuration, Is.EqualTo(60));
        if (success)
        {
            Assert.That(after, Is.GreaterThan(before));
        }
        else
        {
            Assert.That(after, Is.EqualTo(before));
        }
    }

    [TestCase(PlayedGameType.UnPlayed, PlayedGameType.Played)]
    [TestCase(PlayedGameType.Playing, PlayedGameType.Playing)]
    public async Task SteamBatch_MovesPastPrivateAccountAndImportsAllBoundInventories(PlayedGameType original, PlayedGameType expected)
    {
        await using var db = await OpenDatabaseAsync();
        var before = DateTime.UtcNow.AddDays(-10);
        var unavailable = new ApplicationUser { Id = "a", SteamId = "111", LastUpdateSteamInfoTime = before };
        var available = new ApplicationUser { Id = "b", SteamId = "222，333、222", LastUpdateSteamInfoTime = before };
        Entry Game(string id) => new()
        {
            Type = EntryType.Game, Name = "Game " + id,
            Releases = [new() { PublishPlatformType = PublishPlatformType.Steam, Type = GameReleaseType.Official, Link = id }]
        };
        var game = Game("1");
        game.PlayedGames.Add(new PlayedGame { ApplicationUser = available, Type = original });
        db.AddRange(unavailable, game, Game("2"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var requests = new List<string>();
        await using var provider = SteamProvider(uri =>
        {
            var id = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query)["steamid"].ToString();
            requests.Add(id);
            return id switch
            {
                "222" => """{"response":{"game_count":1,"games":[{"appid":1,"playtime_forever":100}]}}""",
                "333" => """{"response":{"game_count":1,"games":[{"appid":2,"playtime_forever":200}]}}""",
                _ => """{"response":{}}"""
            };
        });
        await SteamService(db, provider).BatchUpdateUserSteamInfo(1);
        db.ChangeTracker.Clear();
        await SteamService(db, provider).BatchUpdateUserSteamInfo(1);

        Assert.That(requests, Is.EqualTo(new[] { "111", "222", "333" }));
        Assert.That((await db.Users.AsNoTracking().SingleAsync(u => u.Id == "a")).LastUpdateSteamInfoTime, Is.EqualTo(before));
        Assert.That((await db.Users.AsNoTracking().SingleAsync(u => u.Id == "b")).LastUpdateSteamInfoTime, Is.GreaterThan(before));
        var games = await db.Set<PlayedGame>().AsNoTracking().Where(g => g.ApplicationUserId == "b").ToListAsync();
        Assert.That(games.All(g => g.IsInSteam), Is.True);
        var updated = games.Single(g => g.EntryId == game.Id);
        Assert.That((updated.Type, updated.PlayDuration), Is.EqualTo((expected, 100L)));
        var added = games.Single(g => g.EntryId != game.Id);
        Assert.That((added.Type, added.PlayDuration), Is.EqualTo((PlayedGameType.Played, 200L)));
    }

    private static ServiceProvider SteamProvider(Func<Uri, string?> inventory)
    {
        var services = new ServiceCollection().AddMemoryCache();
        services.AddHttpClient(ApiHttpClients.ExternalRead).ConfigurePrimaryHttpMessageHandler(() => new Handler(uri =>
        {
            var body = uri.AbsolutePath.Contains("GetPlayerSummaries") ? """{"response":{"players":[]}}""" : inventory(uri);
            return body == null ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }));
        return services.BuildServiceProvider();
    }

    private static SteamInforService SteamService(AppDbContext db, IServiceProvider provider) =>
        new(new RepositoryBase<StoreInfo, long>(db),
            new RepositoryBase<ApplicationUser, string>(db), new RepositoryBase<Entry, int>(db),
            Options.Create(new SteamOptions { BaseAddress = "https://steam.invalid/", ApiToken = "test" }),
            new RepositoryBase<PlayedGame, long>(db), new RepositoryBase<SteamUserInfor, long>(db),
            NullLogger<SteamInforService>.Instance, provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<IMemoryCache>());

    [Test]
    public async Task TimedTasks_WaitForExecutionBeforeAcknowledgingAndDoNotInitializeRpc()
    {
        var transport = new Transport();
        var tasks = new DelayedTaskService();
        var services = new ServiceCollection().AddLogging()
            .AddSingleton<IEventBus>(transport)
            .AddSingleton<IEventBusService, EventBusService>()
            .AddSingleton<ITimedTaskService>(tasks)
            .AddSingleton<IBackgroundTaskService, BackgroundTaskService>();
        await using var provider = services.BuildServiceProvider();
        using var worker = new BackgroundTask(provider);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(timeout.Token);
        try
        {
            var handler = await transport.Subscribed.Task.WaitAsync(timeout.Token);
            var callback = handler(new RunTimedTaskModel { Type = 1 });
            await tasks.Started.Task.WaitAsync(timeout.Token);
            Assert.That(callback.IsCompleted, Is.False);
            tasks.Finish.SetResult();
            await callback.WaitAsync(timeout.Token);
            Assert.That(transport.RpcInitializations, Is.Zero);
        }
        finally
        {
            tasks.Finish.TrySetResult();
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task TimedTasks_ResubscribeAfterConsumerCancellationAndReportStatus()
    {
        var transport = new Transport();
        var status = new BackgroundTaskService();
        await using var provider = new ServiceCollection().AddLogging()
            .AddSingleton<IEventBus>(transport)
            .AddSingleton<IEventBusService, EventBusService>()
            .AddSingleton<IBackgroundTaskService>(status).BuildServiceProvider();
        using var worker = new BackgroundTask(provider);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker.StartAsync(timeout.Token);
        try
        {
            await transport.Subscribed.Task.WaitAsync(timeout.Token);
            Assert.That(status.IsRuning, Is.True);
            transport.Disconnect.SetResult();
            await transport.Disconnected.Task.WaitAsync(timeout.Token);
            Assert.That(status.IsRuning, Is.False);
            await transport.Resubscribed.Task.WaitAsync(timeout.Token);
            Assert.That(status.IsRuning, Is.True);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
        Assert.That(status.IsRuning, Is.False);
    }

    [Test]
    public async Task TimedTask_ChannelLostDuringExecution_RedeliveryIsAcknowledgedWithoutRepeatingWork()
    {
        await using var bus = new EventBusRabbitMQ(Options.Create(new RabbitMqOptions()), NullLogger<EventBusRabbitMQ>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;
        var connected = false;
        var acknowledgements = 0;
        var open = true;
        AsyncEventingBasicConsumer? consumer = null;
        var channel = DispatchProxy.Create<IChannel, MainSiteEditorStateTests.ServiceProxy>();
        ((MainSiteEditorStateTests.ServiceProxy)channel).Handler = (method, args) =>
        {
            switch (method.Name)
            {
                case "add_ChannelShutdownAsync": return null;
                case "get_IsOpen": return open;
                case "QueueDeclareAsync": return Task.FromResult(new QueueDeclareOk("timed_task", 0, 0));
                case "BasicQosAsync": return Task.CompletedTask;
                case "BasicConsumeAsync":
                    consumer = args!.OfType<AsyncEventingBasicConsumer>().Single();
                    return Task.FromResult("tag");
                case "BasicAckAsync":
                    acknowledgements++;
                    return ValueTask.CompletedTask;
                default: throw new NotSupportedException(method.Name);
            }
        };
        Task Subscribe() => bus.ConsumeOnChannelAsync<RunTimedTaskModel>(channel, "timed_task",
            _ => { runs++; return finished.Task; }, value => connected = value, timeout.Token);
        Task Deliver(string id, bool redelivered) => consumer!.HandleBasicDeliverAsync("tag", 1, redelivered, "", "timed_task",
            new BasicProperties { MessageId = id }, "{}"u8.ToArray(), timeout.Token);

        var subscription = Subscribe();
        await consumer!.HandleBasicConsumeOkAsync("tag", timeout.Token);
        Assert.That(connected, Is.True);
        var delivery = Deliver("first", false);
        Assert.That(acknowledgements, Is.Zero);
        open = false;
        finished.SetResult();
        await delivery;
        await subscription.WaitAsync(timeout.Token);
        Assert.That(connected, Is.False);
        open = true;
        var next = Subscribe();
        await consumer!.HandleBasicConsumeOkAsync("tag", timeout.Token);
        Assert.That(connected, Is.True);
        await Deliver("first", true);
        await Deliver("second", false);
        Assert.That((runs, acknowledgements), Is.EqualTo((2, 2)));
        await consumer!.HandleBasicCancelAsync("tag", timeout.Token);
        await next.WaitAsync(timeout.Token);
        Assert.That(connected, Is.False);
    }

    [Test]
    public void Moderation_NullReplyDoesNotPassChecks()
    {
        var checks = new SensitiveWordService(NullLogger<SensitiveWordService>.Instance, new EventBusService(new Transport()));
        Assert.ThrowsAsync<InvalidOperationException>(() => checks.Check("sample"));
        Assert.ThrowsAsync<InvalidOperationException>(() => checks.Check(["sample"]));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SensitiveWordsResultModel>("{}"));
    }

    [Test]
    public async Task ExpoPublicQueriesExcludeHiddenTicketsAndHiddenActivities()
    {
        await using var db = await OpenDatabaseAsync();
        var activity = new ExpoActivity { Name = "Public", Tickets = [new() { Nickname = "Visible" }, new() { Hidden = true }] };
        var hidden = new ExpoActivity { Name = "Hidden", Hidden = true, Tickets = [new()] };
        db.AddRange(activity, hidden);
        await db.SaveChangesAsync();
        var helper = DispatchProxy.Create<IAppHelper, SectionProxy>();
        var controller = new ExpoAPIController(null, helper, null, null, null, null, null, null, null, null, null, null, null,
            new RepositoryBase<ExpoActivity, long>(db), new RepositoryBase<ExpoTicket, long>(db), null)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.GetActivityAsync(activity.Id);
        Assert.That(result.Value?.TicketCount, Is.EqualTo(1));
        Assert.That(result.Value?.Tickets.Single().Nickname, Is.EqualTo("Visible"));
        Assert.That((await controller.GetActivityAsync(hidden.Id)).Result, Is.InstanceOf<NotFoundObjectResult>());
        Assert.That((await controller.GetAllActivitiesAsync().SingleAsync()).TicketCount, Is.EqualTo(1));
        Assert.That(await controller.GetTicketsByActivityAsync(hidden.Id).AnyAsync(), Is.False);
        Assert.That((await controller.GetTicketAsync(activity.Tickets[1].Id)).Result, Is.InstanceOf<NotFoundObjectResult>());
        var tickets = new TicketIdEncryption(Guid.NewGuid().ToString("N"));
        var encryptedId = tickets.EncryptTicketId(hidden.Tickets.Single().Id);
        Assert.That((await controller.GetTicketByEncryptedIdAsync(tickets, encryptedId)).Result, Is.InstanceOf<NotFoundObjectResult>());
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "test"));
        Assert.That((await controller.GetTicketAsync(activity.Tickets[1].Id)).Value?.Hidden, Is.True);
        var share = (await controller.GenerateTicketShareLinkAsync(tickets, hidden.Tickets.Single().Id)).Value!;
        controller.HttpContext.User = new ClaimsPrincipal();
        var shared = await controller.GetTicketByEncryptedIdAsync(tickets, share.EncryptedId, share.Token);
        Assert.That(shared.Value?.Id, Is.EqualTo(hidden.Tickets.Single().Id));
    }

    [TestCase(nameof(ExpoAPIController.GenerateTicketShareLinkAsync))]
    [TestCase(nameof(ExpoAPIController.EditTicketAsync))]
    [TestCase(nameof(ExpoAPIController.EditActivityAsync))]
    [TestCase(nameof(ExpoAPIController.ListTicket))]
    [TestCase(nameof(ExpoAPIController.ListActivity))]
    public void ExpoTicketManagementIsRestrictedToAdmins(string action)
    {
        var actions = typeof(ExpoAPIController).GetMethods().Where(m => m.Name == action).ToList();
        Assert.That(actions, Is.Not.Empty);
        Assert.That(actions.All(m => m.GetCustomAttributes<AuthorizeAttribute>().Any(a => a.Roles == "Admin")), Is.True);
    }

    private static async Task<AppDbContext> OpenDatabaseAsync()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private sealed class Handler(Func<Uri, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(send(request.RequestUri!));
    }

    private sealed class DelayedTaskService : ITimedTaskService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task RunTimedTask(RunTimedTaskModel model)
        {
            Started.TrySetResult();
            return Finish.Task;
        }
    }

    private sealed class Transport : IEventBus
    {
        public TaskCompletionSource<Func<RunTimedTaskModel, Task>> Subscribed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int RpcInitializations { get; private set; }
        public Task SubscribeMessagesAsync<T>(string queue, Func<T, Task> handler, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public TaskCompletionSource Disconnect { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Disconnected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resubscribed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task ConsumeMessagesAsync<T>(string queue, Func<T, Task> handler, Action<bool> setConnected, CancellationToken cancellationToken)
        {
            setConnected(true);
            if (!Subscribed.TrySetResult((Func<RunTimedTaskModel, Task>)(object)handler))
            {
                Resubscribed.SetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            await Disconnect.Task.WaitAsync(cancellationToken);
            setConnected(false);
            Disconnected.SetResult();
        }

        public Task InitRpcClientAsync(CancellationToken cancellationToken = default)
        {
            RpcInitializations++;
            throw new TimeoutException();
        }

        public Task<TOutput> CallRpcAsync<TInput, TOutput>(string queue, TInput input, CancellationToken cancellationToken = default)
            => Task.FromResult(default(TOutput)!);
        public Task SendMessageAsync<T>(string queue, T message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task CreateRpcServerAsync<TInput, TOutput>(string queue, Func<TInput, Task<TOutput>> handler, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
