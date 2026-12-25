#nullable enable
using CnGalWebSite.APIServer.Application.News;
using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.Core.Services;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DrawingBed.Services;
using CnGalWebSite.EventBus.Configuration;
using CnGalWebSite.EventBus.Models;
using CnGalWebSite.EventBus.Services;
using CnGalWebSite.Expo.Oidc;
using CnGalWebSite.IdentityServer.Admin.SSR.Controllers;
using CnGalWebSite.IdentityServer.Admin.SSR.Models;
using CnGalWebSite.IdentityServer.Admin.SSR.Plumbing;
using CnGalWebSite.IdentityServer.Admin.SSR.Services;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Models.GPT;
using CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService;
using CnGalWebSite.Kanban.ChatGPT.Services.SelfAnalysisService;
using CnGalWebSite.Kanban.ChatGPT.Services.Storage;
using CnGalWebSite.Kanban.ChatGPT.Services.UserAnalysisService;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Extensions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using RabbitMQ.Client;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace CnGalWebSite.UnitTest
{
    [TestFixture]
    public class Phase4MigrationTests
    {
        // ===================== M1: OIDC Token Management =====================

        [Test]
        public async Task ExpoTokenStore_IsolatesMultipleSessionsAndHandlesAnonymousUsers()
        {
            using var cache = new ExpoTokenCache(sizeLimit: 100);
            var store = new BoundedMemoryUserTokenStore(cache);

            // Anonymous principal must fail gracefully without throwing
            var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
            var anonResult = await store.GetTokenAsync(anonymous);
            Assert.That(anonResult.Succeeded, Is.False);

            // Same subject ("user-42") logged in on two different devices/sessions
            var sessionA = CreatePrincipal("user-42", "session-a");
            var sessionB = CreatePrincipal("user-42", "session-b");

            await store.StoreTokenAsync(sessionA, CreateSampleUserToken("token-a", "refresh-a"));
            await store.StoreTokenAsync(sessionB, CreateSampleUserToken("token-b", "refresh-b"));

            var gotA = await store.GetTokenAsync(sessionA);
            var gotB = await store.GetTokenAsync(sessionB);
            Assert.Multiple(() =>
            {
                Assert.That(gotA.WasSuccessful(out var tokenA), Is.True);
                Assert.That(tokenA?.TokenForSpecifiedParameters?.AccessToken.ToString(), Is.EqualTo("token-a"));
                Assert.That(gotB.WasSuccessful(out var tokenB), Is.True);
                Assert.That(tokenB?.TokenForSpecifiedParameters?.AccessToken.ToString(), Is.EqualTo("token-b"));
            });

            // Clearing session A must NOT affect session B
            await store.ClearTokenAsync(sessionA);
            Assert.That((await store.GetTokenAsync(sessionA)).Succeeded, Is.False);
            Assert.That((await store.GetTokenAsync(sessionB)).Succeeded, Is.True);
        }

        [Test]
        public async Task ExpoTokenCache_RespectsBoundedSizeLimit()
        {
            using var cache = new ExpoTokenCache(sizeLimit: 2);
            var store = new BoundedMemoryUserTokenStore(cache);

            for (var i = 0; i < 5; i++)
            {
                var p = CreatePrincipal($"user-{i}", $"sess-{i}");
                await store.StoreTokenAsync(p, CreateSampleUserToken($"tok-{i}", null));
            }

            // Bounded MemoryCache must cap stored entries at <= sizeLimit (never grow unboundedly)
            var hitCount = 0;
            for (var i = 0; i < 5; i++)
            {
                var result = await store.GetTokenAsync(CreatePrincipal($"user-{i}", $"sess-{i}"));
                if (result.Succeeded)
                {
                    hitCount++;
                }
            }

            Assert.That(hitCount, Is.InRange(1, 2));
        }

        [Test]
        public void AdminSsrAccountController_ResolveSafeReturnUrlBlocksOpenRedirectsAndAllowsValidPaths()
        {
            Assert.Multiple(() =>
            {
                Assert.That(AccountController.ResolveSafeReturnUrl(""), Is.EqualTo("/"));
                Assert.That(AccountController.ResolveSafeReturnUrl("users"), Is.EqualTo("/users"));
                Assert.That(AccountController.ResolveSafeReturnUrl("/users?page=2"), Is.EqualTo("/users?page=2"));
                Assert.That(AccountController.ResolveSafeReturnUrl("https://admin.cngal.org/users/edit/1?tab=2"), Is.EqualTo("/users/edit/1?tab=2"));
                Assert.That(AccountController.ResolveSafeReturnUrl("//evil.com/phish"), Is.EqualTo("/"));
                Assert.That(AccountController.ResolveSafeReturnUrl("/\\evil.com"), Is.EqualTo("/"));
                Assert.That(AccountController.ResolveSafeReturnUrl("javascript:alert(1)"), Is.EqualTo("/"));
                Assert.That(AccountController.ResolveSafeReturnUrl("https://evil.com/phish"), Is.EqualTo("/phish"));
            });
        }

        [Test]
        public async Task AdminSsrTokenStoreService_ReturnsNullOnNonSuccessStatusAndValidatesAccessToken()
        {
            var statusCode = HttpStatusCode.NotFound;
            var responseBody = """{"title":"Not Found","status":404}""";
            var factory = new SingleHandlerHttpClientFactory(new DelegateHttpHandler(_ =>
                Task.FromResult(new HttpResponseMessage(statusCode)
                {
                    Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
                })));

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TokenAPI"] = "https://oauth2.example/api/tokens/",
                    ["TokenAPISecret"] = "secret",
                })
                .Build();

            var service = new TokenStoreService(factory, NullLogger<TokenStoreService>.Instance, config);

            // 404 ProblemDetails must return null, NOT an empty AppUserAccessToken object
            var missing = await service.GetAsync("user-1");
            Assert.That(missing, Is.Null);

            // 200 OK with valid AccessToken must deserialize cleanly
            statusCode = HttpStatusCode.OK;
            responseBody = """{"userId":"user-1","accessToken":"abc.def.ghi","refreshToken":"ref-1","expiration":"2030-01-01T00:00:00+00:00"}""";
            var valid = await service.GetAsync("user-1");
            Assert.Multiple(() =>
            {
                Assert.That(valid, Is.Not.Null);
                Assert.That(valid!.AccessToken, Is.EqualTo("abc.def.ghi"));
                Assert.That(valid.RefreshToken, Is.EqualTo("ref-1"));
            });
        }

        [Test]
        public async Task AdminSsrServerSideTokenStore_HandlesUnauthenticatedAndRoundTripsTokens()
        {
            var memory = new Dictionary<string, AppUserAccessToken>();
            var stubService = new InMemoryTokenStoreService(memory);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["ClientId"] = "ids_admin_client" })
                .Build();
            var store = new ServerSideTokenStore(stubService, config);

            // Unauthenticated user returns failure without throwing
            var anon = await store.GetTokenAsync(new ClaimsPrincipal(new ClaimsIdentity()));
            Assert.That(anon.Succeeded, Is.False);

            var user = CreatePrincipal("admin-1", sessionId: null);
            await store.StoreTokenAsync(user, CreateSampleUserToken("admin-access", "admin-refresh"));

            var fetched = await store.GetTokenAsync(user);
            Assert.Multiple(() =>
            {
                Assert.That(fetched.WasSuccessful(out var pair), Is.True);
                Assert.That(pair?.TokenForSpecifiedParameters?.AccessToken.ToString(), Is.EqualTo("admin-access"));
                Assert.That(pair?.RefreshToken?.RefreshToken.ToString(), Is.EqualTo("admin-refresh"));
            });

            await store.ClearTokenAsync(user);
            Assert.That((await store.GetTokenAsync(user)).Succeeded, Is.False);
        }

        [Test]
        public async Task AdminTokenStore_RefreshAndLogoutAreScopedToEachLogin()
        {
            var store = new ServerSideTokenStore(new InMemoryTokenStoreService(new()), new ConfigurationBuilder().Build());
            var first = CreatePrincipal("admin-1", null);
            var second = CreatePrincipal("admin-1", null);
            await store.StoreTokenAsync(first, CreateSampleUserToken("one", "refresh-1"));
            await store.StoreTokenAsync(second, CreateSampleUserToken("two", "refresh-2"));

            // 模拟 Cookie 反序列化后用新的 ClaimsPrincipal 刷新令牌。
            var restored = new ClaimsPrincipal(new ClaimsIdentity(first.Claims, "cookies"));
            var firstResult = await store.GetTokenAsync(restored);
            Assert.That(firstResult.WasSuccessful(out var original), Is.True);
            Assert.That(original?.TokenForSpecifiedParameters?.AccessToken.ToString(), Is.EqualTo("one"));
            await store.StoreTokenAsync(restored, CreateSampleUserToken("updated", "refresh-3"));
            Assert.That((await store.GetTokenAsync(first)).WasSuccessful(out var updated), Is.True);
            Assert.That(updated?.TokenForSpecifiedParameters?.AccessToken.ToString(), Is.EqualTo("updated"));
            await store.ClearTokenAsync(restored);
            Assert.That((await store.GetTokenAsync(first)).Succeeded, Is.False);
            Assert.That((await store.GetTokenAsync(second)).WasSuccessful(out var remaining), Is.True);
            Assert.That(remaining?.TokenForSpecifiedParameters?.AccessToken.ToString(), Is.EqualTo("two"));
            Assert.That((await store.GetTokenAsync(CreatePrincipal("admin-1", null))).Succeeded, Is.False);
        }

        // ===================== M2: RabbitMQ 7.3.1 EventBus =====================

        [Test]
        public async Task RabbitMqChannelPool_ReusesOpenChannelsAndDiscardsClosedAndExcessChannels()
        {
            var created = new List<FakeChannelState>();
            await using var pool = new RabbitMqChannelPool(_ =>
            {
                var state = new FakeChannelState { IsOpen = true };
                created.Add(state);
                return Task.FromResult(CreateFakeChannel(state));
            }, maxRetained: 2);

            // Rent and return open channel -> reused on next rent
            var ch1 = await pool.RentAsync();
            await pool.ReturnAsync(ch1);
            Assert.That(pool.RetainedCount, Is.EqualTo(1));

            var ch1Again = await pool.RentAsync();
            Assert.That(ReferenceEquals(ch1, ch1Again), Is.True);
            Assert.That(created.Count, Is.EqualTo(1));

            // Returning a closed channel must dispose it and NOT retain it
            created[0].IsOpen = false;
            await pool.ReturnAsync(ch1Again);
            Assert.Multiple(() =>
            {
                Assert.That(pool.RetainedCount, Is.Zero);
                Assert.That(created[0].DisposeCount, Is.EqualTo(1));
            });

            // Exceeding maxRetained=2 disposes excess channel immediately
            var a = await pool.RentAsync();
            var b = await pool.RentAsync();
            var c = await pool.RentAsync();
            await pool.ReturnAsync(a);
            await pool.ReturnAsync(b);
            await pool.ReturnAsync(c);
            Assert.Multiple(() =>
            {
                Assert.That(pool.RetainedCount, Is.EqualTo(2));
                Assert.That(created[3].DisposeCount, Is.EqualTo(1));
            });

            // DisposeAsync disposes remaining retained channels
            await pool.DisposeAsync();
            Assert.Multiple(() =>
            {
                Assert.That(pool.RetainedCount, Is.Zero);
                Assert.That(created[1].DisposeCount, Is.EqualTo(1));
                Assert.That(created[2].DisposeCount, Is.EqualTo(1));
            });
        }

        [Test]
        public async Task EventBusRabbitMQ_RpcDuringRecoveryPreservesTheSubscriptionConnection()
        {
            var state = new FakeChannelState { IsOpen = false };
            var connection = DispatchProxy.Create<IConnection, FakeChannelProxy>();
            ((FakeChannelProxy)(object)connection).State = state;
            await using var bus = new EventBusRabbitMQ(Options.Create(new RabbitMqOptions()), NullLogger<EventBusRabbitMQ>.Instance);
            var field = typeof(EventBusRabbitMQ).GetField("_connection", BindingFlags.Instance | BindingFlags.NonPublic)!;
            field.SetValue(bus, connection);

            Assert.ThrowsAsync<InvalidOperationException>(() => bus.InitRpcClientAsync());
            Assert.ThrowsAsync<InvalidOperationException>(() => bus.CallRpcAsync<string, string>("echo", "ping"));
            Assert.That(field.GetValue(bus), Is.SameAs(connection));
            Assert.That(state.DisposeCount, Is.Zero);
            await bus.DisposeAsync();
            Assert.That(state.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void EventBusRabbitMQ_PayloadSerializationMatchesLegacyWireFormat()
        {
            var taskModel = new RunTimedTaskModel
            {
                Type = 3,
                Note = "SyncSteam",
                Parameter = "limit=10",
            };
            var bytes = EventBusRabbitMQ.SerializePayload(taskModel);
            var json = Encoding.UTF8.GetString(bytes);

            // Default PascalCase System.Text.Json format must stay byte-compatible with pre-Phase 4 brokers
            Assert.That(json, Does.Contain("\"Type\":3"));
            Assert.That(json, Does.Contain("\"Note\":\"SyncSteam\""));

            var roundTripped = EventBusRabbitMQ.DeserializePayload<RunTimedTaskModel>(bytes);
            Assert.Multiple(() =>
            {
                Assert.That(roundTripped.Type, Is.EqualTo(3));
                Assert.That(roundTripped.Note, Is.EqualTo("SyncSteam"));
                Assert.That(roundTripped.Parameter, Is.EqualTo("limit=10"));
            });
        }

        // ===================== M3: HTTP Resilience 10.11.1 =====================

        [Test]
        public async Task SdkMainSite_StandardResilienceRetriesMarkedGetButNeverRetriesPost()
        {
            var getAttempts = 0;
            var postAttempts = 0;

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddMainSiteSdkCore("https://api.cngal.org/", "https://image.cngal.org/", "https://task.cngal.org/");

            var clientName = typeof(IEntryQueryService).FullName!;
            services.AddHttpClient(clientName).ConfigurePrimaryHttpMessageHandler(() => new DelegateHttpHandler(req =>
            {
                if (req.Method == HttpMethod.Get)
                {
                    var attempt = Interlocked.Increment(ref getAttempts);
                    return Task.FromResult(attempt == 1
                        ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                        : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") });
                }

                Interlocked.Increment(ref postAttempts);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }));

            await using var sp = services.BuildServiceProvider();
            var factory = sp.GetRequiredService<IHttpClientFactory>();
            var client = factory.CreateClient(clientName);

            // Marked GET must retry once on 503 and succeed
            using var getReq = SdkRequestPolicy.Read(HttpMethod.Get, "api/test");
            using var getResp = await client.SendAsync(getReq);
            Assert.Multiple(() =>
            {
                Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(getAttempts, Is.EqualTo(2));
            });

            // Unmarked POST must NEVER retry on 503
            using var postReq = new HttpRequestMessage(HttpMethod.Post, "api/test");
            using var postResp = await client.SendAsync(postReq);
            Assert.Multiple(() =>
            {
                Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(postAttempts, Is.EqualTo(1));
            });
        }

        [Test]
        public async Task SdkMainSite_LongRunningUploadAndKanbanClientsHaveExtendedTimeouts()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddMainSiteSdkCore("https://api.cngal.org/", "https://image.cngal.org/", "https://task.cngal.org/");

            await using var sp = services.BuildServiceProvider();
            var factory = sp.GetRequiredService<IHttpClientFactory>();

            var fileClient = factory.CreateClient(typeof(IFileCommandService).FullName!);
            var kanbanClient = factory.CreateClient(typeof(IKanbanQueryService).FullName!);
            var normalClient = factory.CreateClient(typeof(IEntryQueryService).FullName!);

            Assert.Multiple(() =>
            {
                Assert.That(fileClient.Timeout, Is.EqualTo(TimeSpan.FromSeconds(120)));
                Assert.That(kanbanClient.Timeout, Is.EqualTo(TimeSpan.FromSeconds(70)));
                // StandardResilienceHandler delegates timeout control to Polly TotalRequestTimeout (30s) by setting HttpClient.Timeout = InfiniteTimeSpan
                Assert.That(normalClient.Timeout, Is.EqualTo(Timeout.InfiniteTimeSpan));
            });
        }

        [Test]
        public async Task ApiHttpClients_RegistersAllThreeTiersWithExpectedTimeoutsAndGetOnlyRetry()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddApiHttpClients();

            await using var sp = services.BuildServiceProvider();
            var factory = sp.GetRequiredService<IHttpClientFactory>();

            Assert.Multiple(() =>
            {
                // Tier 1 ExternalRead uses StandardResilienceHandler (Polly TotalRequestTimeout = 30s -> HttpClient.Timeout = InfiniteTimeSpan)
                Assert.That(factory.CreateClient(ApiHttpClients.ExternalRead).Timeout, Is.EqualTo(Timeout.InfiniteTimeSpan));
                Assert.That(factory.CreateClient(ApiHttpClients.Llm).Timeout, Is.EqualTo(TimeSpan.FromSeconds(55)));
                Assert.That(factory.CreateClient(ApiHttpClients.DrawingBedUpload).Timeout, Is.EqualTo(TimeSpan.FromSeconds(120)));
                Assert.That(factory.CreateClient(ApiHttpClients.BackupArchive).Timeout, Is.EqualTo(TimeSpan.FromSeconds(90)));
            });
        }

        // ===================== M4: AI Stack & Atomic JsonFileStorage =====================

        [Test]
        public void DeepSeekCompatibilityPolicy_EndpointAndOptionsHandleDeepSeekVsNonDeepSeek()
        {
            Assert.Multiple(() =>
            {
                Assert.That(DeepSeekCompatibilityPolicy.BuildV1Endpoint("https://api.deepseek.com").AbsoluteUri, Is.EqualTo("https://api.deepseek.com/v1"));
                Assert.That(DeepSeekCompatibilityPolicy.BuildV1Endpoint("https://api.deepseek.com/").AbsoluteUri, Is.EqualTo("https://api.deepseek.com/v1"));
                Assert.That(DeepSeekCompatibilityPolicy.BuildV1Endpoint("https://api.deepseek.com/v1").AbsoluteUri, Is.EqualTo("https://api.deepseek.com/v1"));
                Assert.That(DeepSeekCompatibilityPolicy.BuildV1Endpoint("https://api.deepseek.com/v1/").AbsoluteUri, Is.EqualTo("https://api.deepseek.com/v1"));
            });

            var deepSeekOpts = DeepSeekCompatibilityPolicy.CreateChatOptions("deepseek-flash", 1.3f);
            var openAiOpts = DeepSeekCompatibilityPolicy.CreateChatOptions("gpt-4o", 1.3f);
            Assert.Multiple(() =>
            {
                Assert.That(deepSeekOpts.Temperature, Is.EqualTo(1.3f));
                Assert.That(deepSeekOpts.Reasoning?.Effort, Is.EqualTo(ReasoningEffort.None));
                Assert.That(openAiOpts.Temperature, Is.Null);
                Assert.That(openAiOpts.Reasoning, Is.Null);
            });
        }

        [Test]
        public async Task KanbanChatGPTService_ToolFailureStopsRequestsAndIsNeverCached()
        {
            var tool = AIFunctionFactory.Create((Func<string>)(() => throw new InvalidOperationException("offline")), "lookup");
            var client = new ScriptedChatClient([CreateToolCallResponse("c1", "lookup", new Dictionary<string, object?>())]);
            using var cache = new MemoryCache(new MemoryCacheOptions());
            using var service = CreateKanbanChatGptService(client, cache, [tool], 5);
            var input = new List<ChatCompletionMessage> { new() { Role = "user", Content = "lookup" } };
            var result = await service.SendMessages(input);

            Assert.That(result.Success, Is.False);
            Assert.That(client.Calls, Is.EqualTo(1));
            Assert.That(service.TryGetCache(input), Is.Null);
        }

        [TestCase(false, 33, "66.0%（33）")]
        [TestCase(true, 36, "60.0%（36）")]
        public async Task KanbanChatClient_MapsVendorUsageOnEachSdkResponse(bool useTool, long hits, string summary)
        {
            var calls = 0;
            var http = new SingleHandlerHttpClientFactory(new DelegateHttpHandler(async request =>
            {
                await Task.Yield();
                calls++;
                var body = useTool && calls == 1 ? """
                    {"id":"first","model":"deepseek-flash","object":"chat.completion","created":1890000000,
                     "choices":[{"index":0,"message":{"role":"assistant","tool_calls":[
                       {"id":"c1","type":"function","function":{"name":"lookup","arguments":"{}"}}]},"finish_reason":"tool_calls"}],
                     "usage":{"prompt_tokens":10,"completion_tokens":5,"total_tokens":15,"prompt_cache_hit_tokens":3}}
                    """ : """
                    {"id":"demo","model":"deepseek-flash","object":"chat.completion","created":1890000000,
                     "choices":[{"index":0,"message":{"role":"assistant","content":"OK"},"finish_reason":"stop"}],
                     "usage":{"prompt_tokens":50,"completion_tokens":5,"total_tokens":55,"prompt_cache_hit_tokens":33}}
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }));
            var options = Options.Create(new CnGalWebSite.Kanban.ChatGPT.Configuration.ChatGptOptions
            {
                BaseAddress = "https://mock.invalid", ApiKey = "test"
            });
            var raw = new KanbanChatClientFactory(http, options).CreateChatClient();
            using var client = new ChatClientBuilder(raw).UseFunctionInvocation().Build();
            var response = await client.GetResponseAsync("hello", new ChatOptions
            {
                Tools = [AIFunctionFactory.Create(() => "result", "lookup")]
            });
            Assert.That(calls, Is.EqualTo(useTool ? 2 : 1));
            Assert.That(response.Usage?.CachedInputTokenCount, Is.EqualTo(hits));
            Assert.That(ChatGPTService.FormatUsageSummary(response.Usage), Does.Contain(summary));
        }

        [Test]
        public async Task KanbanChatGPTService_DetectsDuplicateToolCallsWithoutMutatingInput()
        {
            var tool = AIFunctionFactory.Create((string q) => $"result:{q}", "echo_tool", "echo");
            var fakeClient = new ScriptedChatClient(
            [
                CreateToolCallResponse("call-1", "echo_tool", new Dictionary<string, object?> { ["q"] = "same" }),
                CreateToolCallResponse("call-2", "echo_tool", new Dictionary<string, object?> { ["q"] = "same" }),
            ]);

            using var memoryCache = new MemoryCache(new MemoryCacheOptions());
            using var service = CreateKanbanChatGptService(fakeClient, memoryCache, [tool], maxRecursionDepth: 5);

            var input = new List<ChatCompletionMessage>
            {
                new() { Role = "user", Content = "帮我查一下重复工具调用" }
            };

            var result = await service.SendMessages(input);
            Assert.Multiple(() =>
            {
                Assert.That(result.Success, Is.True);
                Assert.That(result.Message, Is.EqualTo("看板娘陷入了重复的操作中..."));
                // Input list must NOT be mutated in-place
                Assert.That(input.Count, Is.EqualTo(1));
            });
        }

        [Test]
        public async Task KanbanChatGPTService_StopsAtMaxRecursionDepth()
        {
            var tool = AIFunctionFactory.Create((int step) => $"step:{step}", "step_tool", "step");
            var fakeClient = new ScriptedChatClient(
            [
                CreateToolCallResponse("call-1", "step_tool", new Dictionary<string, object?> { ["step"] = 1 }),
                CreateToolCallResponse("call-2", "step_tool", new Dictionary<string, object?> { ["step"] = 2 }),
                CreateToolCallResponse("call-3", "step_tool", new Dictionary<string, object?> { ["step"] = 3 }),
            ]);

            using var memoryCache = new MemoryCache(new MemoryCacheOptions());
            using var service = CreateKanbanChatGptService(fakeClient, memoryCache, [tool], maxRecursionDepth: 2);

            var input = new List<ChatCompletionMessage>
            {
                new() { Role = "user", Content = "一直循环下去" }
            };

            var result = await service.SendMessages(input);
            Assert.Multiple(() =>
            {
                Assert.That(result.Success, Is.True);
                Assert.That(result.Message, Is.EqualTo("看板娘陷入了思考的循环中..."));
            });
        }

        [Test]
        public void KanbanChatGPTService_FormatUsageSummaryHandlesZeroDenominatorsAndDeepSeekCacheHits()
        {
            var zeroUsage = new UsageDetails
            {
                InputTokenCount = 0,
                OutputTokenCount = 0,
                TotalTokenCount = 0,
            };
            var zeroSummary = ChatGPTService.FormatUsageSummary(zeroUsage);
            Assert.That(zeroSummary, Does.Contain("回复占比 0.0%"));
            Assert.That(zeroSummary, Does.Contain("命中缓存 0.0%"));
            Assert.That(zeroSummary, Does.Not.Contain("NaN"));

            var normalUsage = new UsageDetails
            {
                InputTokenCount = 200,
                CachedInputTokenCount = 150,
                OutputTokenCount = 50,
                TotalTokenCount = 250,
            };
            var normalSummary = ChatGPTService.FormatUsageSummary(normalUsage);
            Assert.That(normalSummary, Does.Contain("消耗 250 Token"));
            Assert.That(normalSummary, Does.Contain("回复占比 20.0%（50）"));
            Assert.That(normalSummary, Does.Contain("命中缓存 75.0%（150）"));
        }

        [Test]
        public void KanbanFunctionCallingService_ExposesAllSevenTypedAiTools()
        {
            var service = new FunctionCallingService(
                NullLogger<FunctionCallingService>.Instance,
                Options.Create(new CnGalApiOptions { BaseAddress = "https://api.cngal.org/" }),
                new DummyHttpService());

            var names = service.GetAiTools().Select(t => t.Name).ToList();
            Assert.That(names, Is.EquivalentTo(new[]
            {
                "search_cngal",
                "get_entry",
                "get_article",
                "get_latest_games",
                "get_latest_demo_games",
                "get_upcoming_games",
                "get_news",
            }));
        }

        [Test]
        public async Task JsonFileStorage_AtomicSaveLoadListPrefixExpirationAndNoTempFileLeaks()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "cngal-storage-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                await using (var storage = new JsonFileStorage(
                    Options.Create(new PersistentStorageOptions { Directory = tempDir }),
                    NullLogger<JsonFileStorage>.Instance,
                    cleanupInterval: TimeSpan.FromHours(24)))
                {
                    await storage.SaveAsync("user_profile_1", new StorageTestRecord("Alice", 10));
                    await storage.SaveAsync("user_profile_2", new StorageTestRecord("Bob", 20));
                    await storage.SaveAsync("kanban_self_memory_global", new StorageTestRecord("Self", 30));
                    await storage.SaveAsync("user_profile_expired", new StorageTestRecord("Old", 0), TimeSpan.FromMilliseconds(-50));

                    var loaded = await storage.LoadAsync<StorageTestRecord>("user_profile_1");
                    Assert.That(loaded, Is.EqualTo(new StorageTestRecord("Alice", 10)));

                    var userKeys = await storage.ListKeysAsync("user_profile_");
                    Assert.That(userKeys, Is.EquivalentTo(new[] { "user_profile_1", "user_profile_2" }));

                    // No leftover .tmp files
                    Assert.That(Directory.GetFiles(tempDir, "*.tmp"), Is.Empty);

                    // _metadata.json stores relative file names instead of host absolute paths
                    var metadataJson = await File.ReadAllTextAsync(Path.Combine(tempDir, "_metadata.json"));
                    Assert.That(metadataJson, Does.Not.Contain(tempDir.Replace("\\", "\\\\")));
                    Assert.That(metadataJson, Does.Contain("user_profile_1.json"));
                }

                // Fresh instance asynchronously loads persisted metadata cleanly
                await using (var reopened = new JsonFileStorage(
                    Options.Create(new PersistentStorageOptions { Directory = tempDir }),
                    NullLogger<JsonFileStorage>.Instance,
                    cleanupInterval: TimeSpan.FromHours(24)))
                {
                    var loadedAgain = await reopened.LoadAsync<StorageTestRecord>("user_profile_2");
                    Assert.That(loadedAgain, Is.EqualTo(new StorageTestRecord("Bob", 20)));
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Test]
        public async Task JsonFileStorage_KeepsCollidingAndReservedKeysSeparate()
        {
            var dir = Directory.CreateTempSubdirectory("cngal-keys-");
            try
            {
                var options = Options.Create(new PersistentStorageOptions { Directory = dir.FullName });
                await using (var storage = new JsonFileStorage(options, NullLogger<JsonFileStorage>.Instance))
                {
                    await storage.SaveAsync("a/b", "one");
                    await storage.SaveAsync("a_b", "two");
                    await storage.SaveAsync("_metadata", "data");
                    await storage.SaveAsync("a/b", "updated");
                    await storage.DeleteAsync("a_b");
                }

                await using var reopened = new JsonFileStorage(options, NullLogger<JsonFileStorage>.Instance);
                Assert.That(await reopened.LoadAsync<string>("a/b"), Is.EqualTo("updated"));
                Assert.That(await reopened.LoadAsync<string>("_metadata"), Is.EqualTo("data"));
                Assert.That(await reopened.ExistsAsync("a_b"), Is.False);
                Assert.That(dir.GetFiles(), Has.Length.EqualTo(3));
            }
            finally
            {
                dir.Delete(recursive: true);
            }
        }

        [Test]
        public async Task JsonFileStorage_BrokenIndexBlocksWritesAndIsRetriedAfterRecovery()
        {
            var dir = Directory.CreateTempSubdirectory("cngal-index-");
            try
            {
                var options = Options.Create(new PersistentStorageOptions { Directory = dir.FullName });
                JsonFileStorage Open() => new(options, NullLogger<JsonFileStorage>.Instance);
                await using (var initial = Open())
                {
                    await initial.SaveAsync("first", "original");
                }

                var path = Path.Combine(dir.FullName, "_metadata.json");
                var index = await File.ReadAllTextAsync(path);
                await File.WriteAllTextAsync(path, "{");
                await using (var storage = Open())
                {
                    Assert.That(await storage.LoadAsync<string>("first"), Is.Null);
                    Assert.ThrowsAsync<JsonException>(() => storage.SaveAsync("second", "another"));
                    Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("{"));
                    await File.WriteAllTextAsync(path, index);
                    Assert.That(await storage.LoadAsync<string>("first"), Is.EqualTo("original"));
                    await storage.SaveAsync("second", "another");

                    // 索引无法原子替换时，更新必须失败，且旧值仍然可读。
                    File.Move(path, path + ".bak");
                    Directory.CreateDirectory(path);
                    Assert.ThrowsAsync(Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>(),
                        () => storage.SaveAsync("first", "uncommitted"));
                    Directory.Delete(path);
                    File.Move(path + ".bak", path);
                    Assert.That(await storage.LoadAsync<string>("first"), Is.EqualTo("original"));
                }

                await using var reopened = Open();
                Assert.That(await reopened.ListKeysAsync(), Is.EquivalentTo(new[] { "first", "second" }));
                Assert.That(await reopened.LoadAsync<string>("first"), Is.EqualTo("original"));
            }
            finally
            {
                dir.Delete(recursive: true);
            }
        }

        // ===================== M5: FFmpeg Process Transcoder & RSSHelper =====================

        [Test]
        public void FfmpegAudioTranscoder_PathResolutionArgumentsAndDurationParsing()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FfmpegAudioTranscoder.ResolveFfmpegPath("/custom/bin/ffmpeg", isLinuxOverride: true), Is.EqualTo("/custom/bin/ffmpeg"));
                Assert.That(FfmpegAudioTranscoder.ResolveFfmpegPath("", isLinuxOverride: false), Is.EqualTo("ffmpeg"));

                Assert.That(FfmpegAudioTranscoder.ResolveFfprobePath(@"E:\Tools\ffmpeg\bin\ffmpeg.exe"), Is.EqualTo(@"E:\Tools\ffmpeg\bin\ffprobe.exe"));
                Assert.That(FfmpegAudioTranscoder.ResolveFfprobePath(@"\\server\media tools\ffmpeg.EXE"), Is.EqualTo(@"\\server\media tools\ffprobe.exe"));
                Assert.That(FfmpegAudioTranscoder.ResolveFfprobePath("C:/Media/ffmpeg.exe"), Is.EqualTo("C:/Media/ffprobe.exe"));
                Assert.That(FfmpegAudioTranscoder.ResolveFfprobePath("/ffmpeg"), Is.EqualTo("/ffprobe"));
                Assert.That(FfmpegAudioTranscoder.ResolveFfprobePath("/usr/bin/ffmpeg"), Is.EqualTo("/usr/bin/ffprobe"));
                Assert.That(FfmpegAudioTranscoder.ResolveFfprobePath("ffmpeg"), Is.EqualTo("ffprobe"));
            });

            var transcodeArgs = FfmpegAudioTranscoder.BuildTranscodeArguments("/tmp/in.wav", "/tmp/out.mp3");
            Assert.Multiple(() =>
            {
                Assert.That(transcodeArgs, Does.Contain("-nostdin"));
                Assert.That(transcodeArgs, Does.Contain("-vn"));
                Assert.That(transcodeArgs, Does.Contain("-map_metadata"));
                Assert.That(transcodeArgs, Does.Contain("-1"));
                Assert.That(transcodeArgs, Does.Contain("libmp3lame"));
                Assert.That(transcodeArgs, Does.Contain("-qscale:a"));
                // Conflicting CBR flag must NOT be present
                Assert.That(transcodeArgs, Does.Not.Contain("-b:a"));
                Assert.That(transcodeArgs[^1], Is.EqualTo("/tmp/out.mp3"));
            });

            Assert.Multiple(() =>
            {
                Assert.That(FfmpegAudioTranscoder.TryParseDurationSeconds("15.046531\r\n", out var d), Is.True);
                Assert.That(d.TotalSeconds, Is.EqualTo(15.046531).Within(0.0001));
                Assert.That(FfmpegAudioTranscoder.TryParseDurationSeconds("N/A\n", out _), Is.False);
                Assert.That(FfmpegAudioTranscoder.TryParseDurationSeconds("-5.0", out _), Is.False);
                Assert.That(FfmpegAudioTranscoder.TryParseDurationSeconds("", out _), Is.False);
            });
        }

        [Test]
        public void RssHelper_ParsesMissingAuthorDcCreatorBlocksDtdAndParsesHeyBoxJson()
        {
            const string sampleXml = """
                <?xml version="1.0" encoding="UTF-8"?>
                <rss version="2.0" xmlns:dc="http://purl.org/dc/elements/1.1/">
                  <channel>
                    <title>某制作组的微博</title>
                    <image><url>https://img.example/avatar.jpg</url></image>
                    <item>
                      <title>动态一</title>
                      <pubDate>Thu, 24 Dec 2026 12:00:00 GMT</pubDate>
                      <dc:creator>制作组A</dc:creator>
                      <description><![CDATA[<p>内容1</p>]]></description>
                      <link>https://t.bilibili.com/1</link>
                    </item>
                    <item>
                      <title>动态二（无作者无时间）</title>
                      <description>内容2</description>
                      <link>https://t.bilibili.com/2</link>
                    </item>
                  </channel>
                </rss>
                """;

            var items = RSSHelper.ParseRssItems(sampleXml, OriginalRSSType.Bilibili);
            var (name, imageUrl) = RSSHelper.ParseWeiboChannelInfo(sampleXml);

            Assert.Multiple(() =>
            {
                Assert.That(name, Is.EqualTo("某制作组"));
                Assert.That(imageUrl, Is.EqualTo("https://img.example/avatar.jpg"));
                Assert.That(items, Has.Count.EqualTo(2));
                Assert.That(items[0].Author, Is.EqualTo("制作组A"));
                Assert.That(items[0].PublishTime, Is.EqualTo(new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc)));
                Assert.That(items[1].Author, Is.EqualTo(string.Empty));
                Assert.That(items[1].PublishTime, Is.EqualTo(DateTime.MinValue));
            });

            // DTD entity expansion must be prohibited
            const string dtdXml = """
                <?xml version="1.0"?>
                <!DOCTYPE lolz [<!ENTITY lol "lol">]>
                <rss><channel><item><title>&lol;</title></item></channel></rss>
                """;
            Assert.Throws<XmlException>(() => RSSHelper.ParseRssItems(dtdXml, OriginalRSSType.Weibo));

            // HeyBox JSON parsing + double-encoded imgs + fromTime filtering
            const string heyBoxJson = """
                {
                  "data": [
                    {
                      "create_at": "2026-12-20T00:00:00Z",
                      "title": "旧动态",
                      "username": "OldUser",
                      "description": "old",
                      "share_url": "https://xiaoheihe.cn/old",
                      "imgs": "[]"
                    },
                    {
                      "create_at": "2026-12-24T10:00:00Z",
                      "title": "新动态",
                      "username": "NewUser",
                      "description": "正文",
                      "share_url": "https://xiaoheihe.cn/new",
                      "imgs": "[\"https://img.example/1.png\",\"https://img.example/2.png\"]"
                    }
                  ]
                }
                """;
            var heyBoxItems = RSSHelper.ParseHeyBoxJson(heyBoxJson, new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc));
            Assert.Multiple(() =>
            {
                Assert.That(heyBoxItems, Has.Count.EqualTo(1));
                Assert.That(heyBoxItems[0].Title, Is.EqualTo("新动态"));
                Assert.That(heyBoxItems[0].Author, Is.EqualTo("NewUser"));
                Assert.That(heyBoxItems[0].Description, Does.Contain("<img src=\"https://img.example/1.png\" />"));
                Assert.That(heyBoxItems[0].Description, Does.Contain("<img src=\"https://img.example/2.png\" />"));
            });
        }

        [TestCase("2026-12-24 18:00:00")]
        [TestCase("2026-12-24T18:00:00+08:00")]
        [TestCase("2026-12-24T10:00:00Z")]
        [TestCase("2026-12-24T05:00:00-05:00")]
        public void HeyBox_OnlyUnzonedTimesUseBeijingTime(string raw)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new { data = new[] { new { create_at = raw } } });
            var expected = new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);
            var actual = RSSHelper.ParseHeyBoxJson(json, expected.AddSeconds(-1)).Single().PublishTime;
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(actual.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(RSSHelper.ParseHeyBoxJson(json, expected), Is.Empty);
        }

        // ===================== Test Helpers =====================

        private static ClaimsPrincipal CreatePrincipal(string sub, string? sessionId)
        {
            var claims = new List<Claim> { new("sub", sub) };
            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                claims.Add(new Claim(BoundedMemoryUserTokenStore.SessionClaimType, sessionId));
            }

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        }

        private static UserToken CreateSampleUserToken(string accessToken, string? refreshToken) => new()
        {
            AccessToken = AccessToken.Parse(accessToken),
            AccessTokenType = AccessTokenType.ParseOrDefault("Bearer"),
            Expiration = DateTimeOffset.UtcNow.AddHours(1),
            RefreshToken = string.IsNullOrWhiteSpace(refreshToken) ? null : RefreshToken.Parse(refreshToken),
            ClientId = ClientId.Parse("test_client"),
        };

        private static ChatResponse CreateToolCallResponse(string callId, string toolName, IDictionary<string, object?> args) =>
            new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(callId, toolName, args)]));

        private static ChatGPTService CreateKanbanChatGptService(
            IChatClient fakeClient,
            IMemoryCache memoryCache,
            IReadOnlyList<AITool> tools,
            int maxRecursionDepth)
        {
            var options = Options.Create(new CnGalWebSite.Kanban.ChatGPT.Configuration.ChatGptOptions
            {
                ApiKey = "test-key",
                BaseAddress = "https://mock.local",
                Model = "deepseek-flash",
                GlobalRequestsPerMinute = 100,
                GlobalRequestsPerDay = 1000,
                MaxRecursionDepth = maxRecursionDepth,
                EnableFunctionCalling = true,
                DisablePersonalizedSystem = true,
            });

            return new ChatGPTService(
                new SingleHandlerHttpClientFactory(new DelegateHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)))),
                new FixedChatClientFactory(fakeClient),
                options,
                NullLogger<ChatGPTService>.Instance,
                memoryCache,
                new FixedToolsFunctionCallingService(tools),
                new NoOpSelfAnalysisService(),
                new NoOpUserAnalysisService());
        }

        private sealed record StorageTestRecord(string Name, int Score);

        internal sealed class FakeChannelState
        {
            public bool IsOpen { get; set; }
            public int DisposeCount { get; set; }
        }

        private static IChannel CreateFakeChannel(FakeChannelState state)
        {
            var proxy = DispatchProxy.Create<IChannel, FakeChannelProxy>();
            ((FakeChannelProxy)(object)proxy).State = state;
            return proxy;
        }

        public class FakeChannelProxy : DispatchProxy
        {
            internal FakeChannelState State { get; set; } = null!;

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                if (targetMethod?.Name == "get_IsOpen")
                {
                    return State.IsOpen;
                }

                if (targetMethod?.Name == "DisposeAsync")
                {
                    State.DisposeCount++;
                    State.IsOpen = false;
                    return ValueTask.CompletedTask;
                }

                if (targetMethod?.Name == "Dispose")
                {
                    State.DisposeCount++;
                    State.IsOpen = false;
                    return null;
                }

                throw new NotImplementedException(targetMethod?.Name);
            }
        }

        private sealed class DelegateHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => handler(request);
        }

        private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
        }

        private sealed class InMemoryTokenStoreService(Dictionary<string, AppUserAccessToken> backing) : ITokenStoreService
        {
            public Task<AppUserAccessToken?> GetAsync(string id, CancellationToken cancellationToken = default)
                => Task.FromResult(backing.TryGetValue(id, out var token) ? token : null);

            public Task SetAsync(AppUserAccessToken model, CancellationToken cancellationToken = default)
            {
                backing[model.UserId] = model;
                return Task.CompletedTask;
            }

            public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
            {
                backing.Remove(id);
                return Task.CompletedTask;
            }
        }

        private sealed class FixedChatClientFactory(IChatClient client) : IKanbanChatClientFactory
        {
            public IChatClient CreateChatClient(string? modelOverride = null) => client;
        }

        private sealed class FixedToolsFunctionCallingService(IReadOnlyList<AITool> tools) : IFunctionCallingService
        {
            public IReadOnlyList<AITool> GetAiTools() => tools;
        }

        private sealed class NoOpSelfAnalysisService : ISelfAnalysisService
        {
            public Task AnalyzeAndFuseSelfInfoAsync(string reply) => Task.CompletedTask;
        }

        private sealed class NoOpUserAnalysisService : IUserAnalysisService
        {
            public Task AnalyzeAndFuseUserInfoAsync(List<ChatCompletionMessage> messages) => Task.CompletedTask;
            public string ExtractUserIdFromMessage(string content) => string.Empty;
            public Task PerformUserLifecycleManagementAsync(string userId) => Task.CompletedTask;
            public Task PerformBatchUserLifecycleManagementAsync() => Task.CompletedTask;
        }

        private sealed class DummyHttpService : IHttpService
        {
            public Task<TValue?> GetAsync<TValue>(string url) => Task.FromResult<TValue?>(default);
            public Task<TValue?> PostAsync<TModel, TValue>(string url, TModel model) => Task.FromResult<TValue?>(default);
            public Task<HttpClient> GetClientAsync() => Task.FromResult(new HttpClient());
        }

        private sealed class ScriptedChatClient(IEnumerable<ChatResponse> responses) : IChatClient
        {
            private readonly Queue<ChatResponse> _queue = new(responses);
            public int Calls { get; private set; }

            public Task<ChatResponse> GetResponseAsync(
                IEnumerable<ChatMessage> messages,
                ChatOptions? options = null,
                CancellationToken cancellationToken = default)
            {
                Calls++;
                return Task.FromResult(_queue.Count > 0 ? _queue.Dequeue() : new ChatResponse(new ChatMessage(ChatRole.Assistant, "done")));
            }

            public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
                IEnumerable<ChatMessage> messages,
                ChatOptions? options = null,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public object? GetService(Type serviceType, object? serviceKey = null) => null;

            public void Dispose()
            {
            }
        }
    }
}
