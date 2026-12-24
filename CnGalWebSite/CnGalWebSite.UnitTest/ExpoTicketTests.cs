#nullable enable
using CnGalWebSite.DataModel.ViewModel.Expo;
using CnGalWebSite.MainSite.Shared.Components.Features.Admin.Expo;
using CnGalWebSite.MainSite.Shared.Pages.Expo;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Queries;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NUnit.Framework;
using System.Net;
using System.Reflection;
using System.Text;

namespace CnGalWebSite.UnitTest;

#pragma warning disable BL0006 // Renderer is used only by this test harness.
[TestFixture]
public class ExpoTicketTests
{
    // ─── SDK: ExpoQueryService.GetTicketByEncryptedIdAsync ───

    [Test]
    public async Task GetTicketByEncryptedIdAsync_EncodesParametersAndDeserializesModel()
    {
        Uri? capturedUri = null;
        using var client = CreateClient((request, _) =>
        {
            capturedUri = request.RequestUri;
            return Task.FromResult(Json(HttpStatusCode.OK, """
                {
                  "id": 15,
                  "activityId": 3,
                  "activityName": "CnGal 周年庆",
                  "seatInfo": "A区 01",
                  "nickname": "测试用户",
                  "number": 7,
                  "hidden": false,
                  "image": "https://image.cngal.org/ticket.png",
                  "activity": {
                    "id": 3,
                    "name": "CnGal 周年庆",
                    "description": "活动简介",
                    "hidden": false
                  }
                }
                """));
        });
        var service = new ExpoQueryService(client, NullLogger<ExpoQueryService>.Instance);

        var result = await service.GetTicketByEncryptedIdAsync("v2.abc+1/2=", "v2.secret-token");

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(capturedUri?.AbsolutePath, Is.EqualTo("/api/expo/GetTicketByEncryptedId"));
            Assert.That(capturedUri?.Query, Does.Contain("encryptedId=v2.abc%2B1%2F2%3D"));
            Assert.That(capturedUri?.Query, Does.Contain("&token=v2.secret-token"));
            Assert.That(result.Data?.Id, Is.EqualTo(15));
            Assert.That(result.Data?.Activity?.Name, Is.EqualTo("CnGal 周年庆"));
            Assert.That(result.Data?.Image, Is.EqualTo("https://image.cngal.org/ticket.png"));
        });
    }

    [Test]
    public async Task GetTicketByEncryptedIdAsync_BlankIdFailsWithoutSendingRequest()
    {
        var calls = 0;
        using var client = CreateClient((_, _) =>
        {
            calls++;
            return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
        });
        var service = new ExpoQueryService(client, NullLogger<ExpoQueryService>.Instance);

        var result = await service.GetTicketByEncryptedIdAsync("   ");

        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.EqualTo(0));
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error?.Code, Is.EqualTo("EXPO_TICKET_INVALID_ID"));
            Assert.That(result.Error?.StatusCode, Is.EqualTo(400));
        });
    }

    [TestCase(HttpStatusCode.BadRequest, "EXPO_TICKET_INVALID_ID")]
    [TestCase(HttpStatusCode.NotFound, "EXPO_TICKET_NOT_FOUND")]
    [TestCase(HttpStatusCode.InternalServerError, "EXPO_TICKET_QUERY_FAILED")]
    public async Task GetTicketByEncryptedIdAsync_HttpFailuresMapCodeAndNeverLogToken(HttpStatusCode status, string expectedCode)
    {
        const string secretToken = "v2.super-secret-ticket-token-value";
        var logger = new CapturingLogger<ExpoQueryService>();
        using var client = CreateClient((_, _) => Task.FromResult(Json(status, "\"error\"")));
        var service = new ExpoQueryService(client, logger);

        var result = await service.GetTicketByEncryptedIdAsync("v2.encrypted", secretToken);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error?.Code, Is.EqualTo(expectedCode));
            Assert.That(result.Error?.StatusCode, Is.EqualTo((int)status));
            Assert.That(logger.Messages, Is.Not.Empty);
            Assert.That(logger.Messages, Has.None.Contains(secretToken));
        });
    }

    [Test]
    public async Task GetTicketByEncryptedIdAsync_InvalidJsonReturnsInvalidResponse()
    {
        using var client = CreateClient((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "{not-valid-json")));
        var service = new ExpoQueryService(client, NullLogger<ExpoQueryService>.Instance);

        var result = await service.GetTicketByEncryptedIdAsync("v2.encrypted");

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error?.Code, Is.EqualTo("EXPO_TICKET_INVALID_RESPONSE"));
        });
    }

    // ─── SDK: AdminQueryService.GenerateExpoTicketShareLinkAsync ───

    [Test]
    public async Task GenerateExpoTicketShareLinkAsync_ReturnsShareLinkModel()
    {
        Uri? capturedUri = null;
        using var client = CreateClient((request, _) =>
        {
            capturedUri = request.RequestUri;
            return Task.FromResult(Json(HttpStatusCode.OK, """
                {
                  "encryptedId": "v2.xyz",
                  "token": "v2.tok.sig",
                  "shareUrl": "/ticket/v2.xyz?token=v2.tok.sig",
                  "ticketInfo": {
                    "id": 99,
                    "activityName": "线下展会",
                    "seatInfo": "VIP-1",
                    "nickname": "小Cn",
                    "number": 12
                  }
                }
                """));
        });
        var service = new AdminQueryService(client, NullLogger<AdminQueryService>.Instance);

        var result = await service.GenerateExpoTicketShareLinkAsync(99);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(capturedUri?.PathAndQuery, Is.EqualTo("/api/expo/GenerateTicketShareLink?ticketId=99"));
            Assert.That(result.Data?.EncryptedId, Is.EqualTo("v2.xyz"));
            Assert.That(result.Data?.ShareUrl, Is.EqualTo("/ticket/v2.xyz?token=v2.tok.sig"));
            Assert.That(result.Data?.TicketInfo?.ActivityName, Is.EqualTo("线下展会"));
        });
    }

    [TestCase(HttpStatusCode.NotFound, "ADMIN_EXPO_TICKET_SHARE_LINK_NOT_FOUND")]
    [TestCase(HttpStatusCode.InternalServerError, "ADMIN_EXPO_TICKET_SHARE_LINK_QUERY_FAILED")]
    public async Task GenerateExpoTicketShareLinkAsync_HttpFailureReturnsError(HttpStatusCode status, string expectedCode)
    {
        using var client = CreateClient((_, _) => Task.FromResult(Json(status, "\"err\"")));
        var service = new AdminQueryService(client, NullLogger<AdminQueryService>.Instance);

        var result = await service.GenerateExpoTicketShareLinkAsync(99);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error?.Code, Is.EqualTo(expectedCode));
            Assert.That(result.Error?.StatusCode, Is.EqualTo((int)status));
        });
    }

    [Test]
    public async Task GenerateExpoTicketShareLinkAsync_InvalidJsonReturnsInvalidResponse()
    {
        using var client = CreateClient((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "not-json")));
        var service = new AdminQueryService(client, NullLogger<AdminQueryService>.Instance);

        var result = await service.GenerateExpoTicketShareLinkAsync(99);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error?.Code, Is.EqualTo("ADMIN_EXPO_TICKET_SHARE_LINK_INVALID_RESPONSE"));
        });
    }

    // ─── Component: ExpoTicketPage ───

    [Test]
    public async Task ExpoTicketPage_PublicTicketRendersHighPriorityImageAndAllowsSharedCache()
    {
        var ticket = new ExpoTicketViewModel
        {
            Id = 1,
            ActivityName = "十周年展",
            Nickname = "玩家A",
            Number = 7,
            Hidden = false,
            Image = "https://image.cngal.org/ticket-1.png",
            Activity = new ExpoActivityOverviewModel
            {
                Id = 2,
                Name = "十周年展",
                Hidden = false
            }
        };
        var pageResponse = new PageResponseState();
        var (renderer, rootId) = await MountTicketPageAsync(
            (_, _) => Task.FromResult(SdkResult<ExpoTicketViewModel>.Ok(ticket)),
            pageResponse,
            new Dictionary<string, object?> { ["EncryptedId"] = "v2.public" });

        await using (renderer)
        {
            Assert.Multiple(() =>
            {
                Assert.That(pageResponse.Ready, Is.True);
                Assert.That(pageResponse.FailureStatusCode, Is.Null);
                Assert.That(renderer.Attribute(rootId, "src"), Is.EqualTo("https://image.cngal.org/ticket-1.png"));
                Assert.That(renderer.Attribute(rootId, "fetchpriority"), Is.EqualTo("high"));
                Assert.That(renderer.Text(rootId), Does.Contain("查看原图"));
            });
        }
    }

    [TestCase(true, false, null)]
    [TestCase(false, true, null)]
    [TestCase(false, false, "v2.token")]
    public async Task ExpoTicketPage_HiddenOrTokenizedTicketDisablesSharedCache(bool ticketHidden, bool activityHidden, string? token)
    {
        var ticket = new ExpoTicketViewModel
        {
            Id = 2,
            ActivityName = "私密活动",
            Hidden = ticketHidden,
            Image = "https://image.cngal.org/ticket-2.png",
            Activity = new ExpoActivityOverviewModel
            {
                Id = 3,
                Name = "私密活动",
                Hidden = activityHidden
            }
        };
        var pageResponse = new PageResponseState();
        var (renderer, rootId) = await MountTicketPageAsync(
            (_, _) => Task.FromResult(SdkResult<ExpoTicketViewModel>.Ok(ticket)),
            pageResponse,
            new Dictionary<string, object?> { ["EncryptedId"] = "v2.private" },
            page => page.Token = token);

        await using (renderer)
        {
            Assert.Multiple(() =>
            {
                Assert.That(pageResponse.Ready, Is.False, "Hidden or tokenized ticket responses must stay private, no-store.");
                Assert.That(pageResponse.FailureStatusCode, Is.Null);
                Assert.That(renderer.Attribute(rootId, "src"), Is.EqualTo("https://image.cngal.org/ticket-2.png"));
            });
        }
    }

    [Test]
    public async Task ExpoTicketPage_WithoutImageRendersFallbackCardAndSupportsQueryEncryptedId()
    {
        string? receivedId = null;
        string? receivedToken = null;
        var ticket = new ExpoTicketViewModel
        {
            Id = 3,
            Nickname = "观展同好",
            SeatInfo = "B区 12座",
            Number = 7,
            Hidden = false,
            Activity = new ExpoActivityOverviewModel
            {
                Id = 4,
                Name = "Galgame 线下茶会",
                Description = "欢迎来到现场",
                Hidden = false
            }
        };
        var pageResponse = new PageResponseState();
        var (renderer, rootId) = await MountTicketPageAsync(
            (id, token) =>
            {
                receivedId = id;
                receivedToken = token;
                return Task.FromResult(SdkResult<ExpoTicketViewModel>.Ok(ticket));
            },
            pageResponse,
            new Dictionary<string, object?>(),
            page =>
            {
                page.QueryEncryptedId = "v2.from-query";
                page.Token = "v2.tok";
            });

        await using (renderer)
        {
            var text = renderer.Text(rootId);
            Assert.Multiple(() =>
            {
                Assert.That(receivedId, Is.EqualTo("v2.from-query"));
                Assert.That(receivedToken, Is.EqualTo("v2.tok"));
                Assert.That(text, Does.Contain("Galgame 线下茶会"));
                Assert.That(text, Does.Contain("@观展同好"));
                Assert.That(text, Does.Contain("#007"));
                Assert.That(text, Does.Contain("B区 12座"));
            });
        }
    }

    [Test]
    public async Task ExpoTicketPage_MissingEncryptedIdRenders400Error()
    {
        var called = false;
        var pageResponse = new PageResponseState();
        var (renderer, rootId) = await MountTicketPageAsync(
            (_, _) =>
            {
                called = true;
                return Task.FromResult(SdkResult<ExpoTicketViewModel>.Fail("UNEXPECTED", "unexpected", 500));
            },
            pageResponse,
            new Dictionary<string, object?>());

        await using (renderer)
        {
            var text = renderer.Text(rootId);
            Assert.Multiple(() =>
            {
                Assert.That(called, Is.False);
                Assert.That(pageResponse.Ready, Is.False);
                Assert.That(pageResponse.FailureStatusCode, Is.EqualTo(400));
                Assert.That(text, Does.Contain("无效的票根链接"));
                Assert.That(text, Does.Contain("返回首页"));
            });
        }
    }

    [Test]
    public async Task ExpoTicketPage_NotFoundRenders404Error()
    {
        var pageResponse = new PageResponseState();
        var (renderer, rootId) = await MountTicketPageAsync(
            (_, _) => Task.FromResult(SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_NOT_FOUND", "票根不存在、已隐藏或访问令牌已失效", 404)),
            pageResponse,
            new Dictionary<string, object?> { ["EncryptedId"] = "v2.missing" });

        await using (renderer)
        {
            var text = renderer.Text(rootId);
            Assert.Multiple(() =>
            {
                Assert.That(pageResponse.Ready, Is.False);
                Assert.That(pageResponse.FailureStatusCode, Is.EqualTo(404));
                Assert.That(text, Does.Contain("票根不存在"));
                Assert.That(text, Does.Contain("返回首页"));
            });
        }
    }

    // ─── Component: AdminExpoTicketShareCard ───

    [Test]
    public async Task AdminExpoTicketShareCard_RendersAbsoluteShareUrlEncryptedIdCopyCommandsAndHiddenHint()
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<NavigationManager, TestNavigation>()
            .BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);

        var shareLink = new ExpoTicketShareLinkModel
        {
            EncryptedId = "v2.abc123",
            Token = "v2.tok456",
            ShareUrl = "/ticket/v2.abc123?token=v2.tok456",
            TicketInfo = new ExpoTicketShareInfo
            {
                Id = 5,
                ActivityName = "测试展会",
                Nickname = "嘉宾",
                SeatInfo = "A1",
                Number = 8
            }
        };

        var (_, rootId) = await renderer.MountAsync<AdminExpoTicketShareCard>(new Dictionary<string, object?>
        {
            ["ShareLink"] = shareLink,
            ["IsHidden"] = true,
            ["ShowTicketSummary"] = true
        });

        var text = renderer.Text(rootId);
        var commands = renderer.Attributes(rootId, "command").ToList();
        var commandFors = renderer.Attributes(rootId, "commandfor").OfType<string>().ToList();
        var elementIds = renderer.Attributes(rootId, "id").OfType<string>().ToHashSet(StringComparer.Ordinal);

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain("https://www.cngal.org/ticket/v2.abc123?token=v2.tok456"));
            Assert.That(text, Does.Contain("v2.abc123"));
            Assert.That(text, Does.Contain("测试展会"));
            Assert.That(text, Does.Contain("60 分钟内有效"));
            Assert.That(commands, Has.Count.EqualTo(2));
            Assert.That(commands, Has.All.EqualTo("--copy"));
            Assert.That(commandFors, Has.Count.EqualTo(2));
            Assert.That(commandFors.All(elementIds.Contains), Is.True, "Every copy button commandfor must reference a rendered target element id.");
        });
    }

    [Test]
    public async Task AdminExpoTicketShareCard_RendersLoadingAndErrorStates()
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<NavigationManager, TestNavigation>()
            .BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);

        var (_, loadingId) = await renderer.MountAsync<AdminExpoTicketShareCard>(new Dictionary<string, object?>
        {
            ["IsLoading"] = true
        });
        var (_, errorId) = await renderer.MountAsync<AdminExpoTicketShareCard>(new Dictionary<string, object?>
        {
            ["ErrorMessage"] = "密钥未配置"
        });

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Text(loadingId), Does.Contain("正在生成分享链接"));
            Assert.That(renderer.Text(errorId), Does.Contain("密钥未配置"));
        });
    }

    // ─── Helpers ───

    private static async Task<(ComponentRenderer Renderer, int RootId)> MountTicketPageAsync(
        Func<string, string?, Task<SdkResult<ExpoTicketViewModel>>> ticketHandler,
        PageResponseState pageResponse,
        Dictionary<string, object?> parameters,
        Action<ExpoTicketPage>? configure = null)
    {
        var query = DispatchProxy.Create<IExpoQueryService, ServiceProxy>();
        ((ServiceProxy)(object)query).Handler = (method, args) => method.Name switch
        {
            nameof(IExpoQueryService.GetTicketByEncryptedIdAsync) => ticketHandler((string)args![0]!, (string?)args[1]),
            _ => throw new NotSupportedException(method.Name)
        };

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(query)
            .AddSingleton(pageResponse)
            .AddSingleton<NavigationManager, TestNavigation>()
            .AddSingleton<IJSRuntime, NoOpJSRuntime>()
            .BuildServiceProvider();

        var renderer = new ComponentRenderer(services);
        var (_, rootId) = await renderer.MountAsync(parameters, configure);
        return (renderer, rootId);
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        return new HttpClient(new StubHandler(handler))
        {
            BaseAddress = new Uri("https://api.test/")
        };
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }

    public class ServiceProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler = (_, _) => throw new NotSupportedException();
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
    }

    private sealed class NoOpJSRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => ValueTask.FromException<TValue>(new InvalidOperationException("Static SSR test runtime."));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => ValueTask.FromException<TValue>(new InvalidOperationException("Static SSR test runtime."));
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("https://www.cngal.org/", "https://www.cngal.org/admin/manageexpo");
        protected override void NavigateToCore(string uri, bool forceLoad)
        {
            Uri = ToAbsoluteUri(uri).ToString();
            NotifyLocationChanged(false);
        }
    }

    private sealed class ComponentRenderer(IServiceProvider services)
        : Renderer(services, services.GetRequiredService<ILoggerFactory>())
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
        protected override void HandleException(Exception exception) => throw new InvalidOperationException("Component render failed", exception);

        public Task<(T Component, int Id)> MountAsync<T>(Dictionary<string, object?>? parameters = null, Action<T>? configure = null) where T : IComponent => Dispatcher.InvokeAsync(async () =>
        {
            var component = (T)InstantiateComponent(typeof(T));
            configure?.Invoke(component);
            var id = AssignRootComponentId(component);
            await RenderRootComponentAsync(id, ParameterView.FromDictionary(parameters ?? new()));
            return (component, id);
        });

        private RenderTreeFrame[] Frames(int id)
        {
            var frames = GetCurrentRenderTreeFrames(id);
            return frames.Array.Take(frames.Count).ToArray();
        }

        public object? Attribute(int id, string name) => Attributes(id, name).FirstOrDefault();

        public IEnumerable<object?> Attributes(int id, string name) => Frames(id)
            .Where(frame => frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == name)
            .Select(frame => frame.AttributeValue);

        public string Text(int id)
        {
            var parts = new List<string>();
            CollectText(id, parts);
            return string.Join(" ", parts);
        }

        private void CollectText(int id, List<string> parts)
        {
            foreach (var frame in Frames(id))
            {
                if (frame.FrameType == RenderTreeFrameType.Text && !string.IsNullOrEmpty(frame.TextContent))
                {
                    parts.Add(frame.TextContent);
                }
                else if (frame.FrameType == RenderTreeFrameType.Markup && !string.IsNullOrEmpty(frame.MarkupContent))
                {
                    parts.Add(frame.MarkupContent);
                }
                else if (frame.FrameType == RenderTreeFrameType.Component)
                {
                    CollectText(frame.ComponentId, parts);
                }
            }
        }
    }
}
#pragma warning restore BL0006
