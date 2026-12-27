using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using CnGalWebSite.MainSite.Shared.Pages.Space;
using CnGalWebSite.MainSite.Shared.Components.Features.Admin;
using CnGalWebSite.MainSite.Shared.Components.Features.Space;
using CnGalWebSite.SDK.MainSite.Auth;
using CnGalWebSite.Components.Audios;
using CnGalWebSite.Core.Services;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Peripheries;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.DataModel.ViewModel.Videos;
using CarouselList = CnGalWebSite.Shared.MasaComponent.PC.Admin.Carousels.ListCard;
using CarouselEditor = CnGalWebSite.Shared.MasaComponent.PC.Admin.Carousels.EditCard;
using CnGalWebSite.Components.Buttons;
using CnGalWebSite.DrawingBed.Helper.Services;
using CnGalWebSite.Core.Models;
using Masa.Blazor;
using CnGalWebSite.DataModel.ViewModel.Expo;
using CnGalWebSite.MainSite.Shared.Components.Features.Expo;
using CnGalWebSite.MainSite.Shared.Components.Features.Lottery.Draw;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.DrawingBed.Models.DataModels;
using CnGalWebSite.DrawingBed.Models.Sorting;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using CnGalWebSite.MainSite.Shared.Components.DesignSystem;
using CnGalWebSite.MainSite.Shared.Components.Features.Examine;
using CnGalWebSite.MainSite.Shared.Pages.Admin;
using CnGalWebSite.MainSite.Shared.Pages.UserCenter;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.MainSite.Shared.Services.Editing;
using CnGalWebSite.DataModel.ViewModel.EditRecords;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using NUnit.Framework;
using System.Reflection;

namespace CnGalWebSite.UnitTest;

// Exercise rendered components and their actual event callbacks without a browser or backend.
#pragma warning disable BL0006 // Renderer is used only by this test harness.
[TestFixture]
public class MainSiteEditorStateTests
{
    [TestCase(typeof(EstablishEntryViewModel), "词条编辑规范", 2)]
    [TestCase(typeof(CreateArticleViewModel), "文章发表规范", 3)]
    [TestCase(typeof(CreatePeripheryViewModel), "周边编辑规范", 253)]
    [TestCase(typeof(CreateTagViewModel), "标签编辑规范", 254)]
    [TestCase(typeof(CreateVideoViewModel), "视频填写提示", null)]
    public async Task CreateSidebarShowsSubmissionNoteAndMatchingGuide(Type modelType, string title, int? articleId)
    {
        using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime, RecordingJsRuntime>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var model = (BaseEditModel)Activator.CreateInstance(modelType)!;
        model.Note = "草稿中的说明";
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(CgEditLayout.Submission)] = model,
            [nameof(CgEditLayout.Sidebar)] = (RenderFragment)(builder =>
            {
                builder.OpenComponent<CgEditSidebar>(0);
                builder.AddAttribute(1, nameof(CgEditSidebar.IsCreate), true);
                builder.CloseComponent();
            }),
            [nameof(CgEditLayout.ChildContent)] = (RenderFragment)(_ => { })
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () => System.Net.WebUtility.HtmlDecode(
            (await renderer.RenderComponentAsync<CgEditLayout>(parameters)).ToHtmlString()));

        Assert.That(html, Does.Contain("简要说明本次修改（选填）").And.Contain(model.Note).And.Contain(title));
        if (articleId.HasValue)
            Assert.That(html, Does.Contain($"href=\"/articles/index/{articleId}\"").And.Contain("target=\"_blank\""));
        else
            Assert.That(html, Does.Not.Contain("/articles/index/"));
    }

    [Test]
    public async Task BannerAltTextFollowsGameSelectionUntilCustomized()
    {
        List<BannerGame> games = [new() { Id = 1, Name = "星光" }, new() { Id = 2, Name = "夏日" }];
        var query = DispatchProxy.Create<IExamineQueryService, ServiceProxy>();
        ((ServiceProxy)(object)query).Handler = (method, args) => method.Name switch
        {
            nameof(IExamineQueryService.SearchBannerGamesAsync) => Task.FromResult(SdkResult<List<BannerGame>>.Ok(games)),
            nameof(IExamineQueryService.GetBannerGameAsync) => Task.FromResult(SdkResult<BannerGame>.Ok(games.Single(g => g.Id == (int)args![0]!))),
            _ => throw new NotSupportedException(method.Name)
        };
        await using var session = new BannerEditSession(null, "author", query,
            DispatchProxy.Create<IExamineCommandService, ServiceProxy>(), new TestNavigation(), new CgToastService());
        await session.InitializeAsync();
        var items = await session.SearchAsync("游戏", CancellationToken.None);
        await session.SelectAsync(items[0]);
        Assert.That(session.Draft.AltText, Is.EqualTo("星光"));
        await session.SelectAsync(null);
        Assert.That(session.Draft.AltText, Is.Empty);
        await session.SelectAsync(items[1]);
        Assert.That(session.Draft.AltText, Is.EqualTo("夏日"));
        session.Draft.AltText = "夏季特卖";
        await session.SelectAsync(null);
        await session.SelectAsync(items[0]);
        Assert.That(session.Draft.AltText, Is.EqualTo("夏季特卖"));
    }

    [Test]
    public async Task SpaceWithoutIdRedirectsAfterSignInWithoutRemounting()
    {
        var auth = new CascadingValueSource<Task<AuthenticationState>>(
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))), isFixed: false);
        var navigation = new TestNavigation();
        using var services = new ServiceCollection().AddLogging().AddAuthorizationCore().AddSupplyValueFromQueryProvider()
            .AddCascadingValue(_ => auth)
            .AddSingleton<NavigationManager>(navigation)
            .AddSingleton<IMainSiteAuthRequestService, MainSiteAuthRequestService>()
            .AddSingleton<PageResponseState>()
            .AddSingleton(DispatchProxy.Create<ISpaceQueryService, ServiceProxy>())
            .AddSingleton(DispatchProxy.Create<IPlayedGameQueryService, ServiceProxy>())
            .AddSingleton(DispatchProxy.Create<IFavoriteFolderQueryService, ServiceProxy>())
            .AddSingleton(DispatchProxy.Create<IPeripheryQueryService, ServiceProxy>())
            .AddSingleton(DispatchProxy.Create<IAiContentPreferenceService, ServiceProxy>())
            .AddSingleton<IJSRuntime, RecordingJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, root) = await renderer.MountAsync<SpaceIndexPage>();
        Assert.That(renderer.Text(root), Does.Contain("还没有登录"));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "test");
        await auth.NotifyChangedAsync(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity))));
        Assert.That(navigation.Uri, Is.EqualTo("https://test.example/space/index/42"));
        Assert.That(navigation.LastReplace, Is.True);
    }

    [Test]
    public async Task AdminEditorRefreshesOnceForEachRowAndResetsForAdd()
    {
        var http = DispatchProxy.Create<IHttpService, ServiceProxy>();
        var requests = new List<string>();
        ((ServiceProxy)(object)http).Handler = (method, args) =>
        {
            if (method.Name == nameof(IHttpService.PostAsync))
                return Task.FromResult(new QueryResultModel<CarouselOverviewModel, CarouselSortField>());
            var path = (string)args![0]!;
            requests.Add(path);
            return Task.FromResult(new CarouselEditModel { Note = path });
        };
        var collection = new ServiceCollection().AddLogging()
            .AddSingleton(http)
            .AddSingleton(DispatchProxy.Create<IQueryService, ServiceProxy>())
            .AddSingleton<NavigationManager, TestNavigation>()
            .AddSingleton(DispatchProxy.Create<IFileUploadService, ServiceProxy>())
            .AddSingleton<IJSRuntime, RecordingJsRuntime>();
        collection.AddMasaBlazor();
        await using var services = collection.BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, root) = await renderer.MountAsync<MApp>(new()
        {
            ["ChildContent"] = (RenderFragment)(builder =>
            {
                builder.OpenComponent<CarouselList>(0);
                builder.CloseComponent();
            })
        });
        var list = renderer.Descendants<CarouselList>(root).Single();
        Assert.That(renderer.Descendants<CarouselEditor>(root), Is.Empty);
        var edit = EventCallback.Factory.Create<CarouselOverviewModel>(list, list.EditItem);

        // Masa delays the dialog body until its overlay is mounted.
        async Task WaitForEditorAsync(long id)
        {
            await Assert.ThatAsync(() => renderer.Dispatcher.InvokeAsync(() =>
                renderer.Descendants<CarouselEditor>(root).SingleOrDefault()?.Id), Is.EqualTo(id).After(3000).PollEvery(20));
        }

        await renderer.Dispatcher.InvokeAsync(() => edit.InvokeAsync(new() { Id = 1 }));
        await WaitForEditorAsync(1);
        await renderer.Dispatcher.InvokeAsync(() => edit.InvokeAsync(new() { Id = 2 }));
        await WaitForEditorAsync(2);
        var modal = renderer.Descendants<MDialog>(root).Single(dialog => dialog.Value);
        await renderer.Dispatcher.InvokeAsync(() => modal.ValueChanged.InvokeAsync(false));
        Assert.That(modal.Value, Is.False);
        await renderer.Dispatcher.InvokeAsync(() => edit.InvokeAsync(new() { Id = 2 }));
        await WaitForEditorAsync(2);
        await Assert.ThatAsync(() => renderer.Dispatcher.InvokeAsync(() => requests.Count), Is.EqualTo(3).After(3000).PollEvery(20));
        await renderer.Dispatcher.InvokeAsync(() => modal.ValueChanged.InvokeAsync(false));

        var table = renderer.Descendants<CnGalWebSite.Components.DataTables.DataTableCard<CarouselOverviewModel, CarouselSortField>>(root).Single();
        await renderer.Dispatcher.InvokeAsync(() => table.OnClickAdd.InvokeAsync());
        await WaitForEditorAsync(0);
        Assert.That(requests, Is.EqualTo(new[] { "api/home/EditCarousel?id=1", "api/home/EditCarousel?id=2", "api/home/EditCarousel?id=2" }));
    }

    [Test]
    public async Task AudioEditorReopensForTheSelectedRowAndRefreshesTheListOnClose()
    {
        var collection = new ServiceCollection().AddLogging()
            .AddSingleton<NavigationManager, TestNavigation>()
            .AddSingleton(DispatchProxy.Create<IFileUploadService, ServiceProxy>())
            .AddSingleton<IJSRuntime, RecordingJsRuntime>();
        collection.AddMasaBlazor();
        await using var services = collection.BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        List<EditAudioAloneModel> rows = [new() { Name = "第一条", Url = "1.mp3" }, new() { Name = "第二条", Url = "2.mp3" }];
        var (_, root) = await renderer.MountAsync<AudioListEditorCard>(new() { ["Model"] = rows });
        var table = renderer.ChildId<MSimpleTable>(root);
        var edit = renderer.Descendants<MasaButton>(table).Where(button => button.Tooltip == "编辑").ToArray();
        Assert.That(edit, Has.Length.EqualTo(2));
        await renderer.Dispatcher.InvokeAsync(edit[0].OnButtonClick);
        var dialog = renderer.Descendants<AudioEditDialog>(root).Single();
        Assert.That(dialog.Model, Is.SameAs(rows[0]));
        dialog.Model.Name = "新名称";
        var modal = renderer.Descendants<MDialog>(renderer.ChildId<AudioEditDialog>(root)).First();
        await renderer.Dispatcher.InvokeAsync(() => modal.ValueChanged.InvokeAsync(false));
        Assert.That(renderer.Descendants<AudioEditDialog>(root), Is.Empty);
        Assert.That(renderer.SubtreeText(table), Does.Contain("新名称"));
        await renderer.Dispatcher.InvokeAsync(edit[1].OnButtonClick);
        Assert.That(renderer.Descendants<AudioEditDialog>(root).Single().Model, Is.SameAs(rows[1]));
    }

    [Test]
    public async Task Live2DFailedInitializationReleasesControllerAndRetryKeepsTheNewOwner()
    {
        var js = new RecordingJsRuntime
        {
            BeforeInvoke = method => { if (method == "initKanbanLive2D") throw new JSException("test"); }
        };
        await using var service = new KanbanLive2DService(js, new ConfigurationBuilder().Build(),
            DispatchProxy.Create<IKanbanSettingService, ServiceProxy>());
        var first = new ElementReference("first");
        var second = new ElementReference("second");
        Assert.ThrowsAsync<JSException>(() => service.InitAsync("test", 0, first));
        Assert.That(js.Calls.Last(), Is.EqualTo("dispose"));

        js.BeforeInvoke = null;
        await service.InitAsync("test", 0, second);
        await service.ReleaseLive2D(first);
        await service.SetExpression("smile");
        Assert.That(js.Calls.Last(), Is.EqualTo("switchLiv2DExpression"));
        await service.ReleaseLive2D(second);
        await service.SetExpression("smile");
        Assert.That(js.Calls.Last(), Is.EqualTo("dispose"));
        Assert.That(js.Calls.Count(method => method == "dispose"), Is.EqualTo(2));
    }

    [Test]
    public async Task MarkdownEditor_OnlySendsChangedParametersToTheBrowser()
    {
        var js = new RecordingJsRuntime();
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<IJSRuntime>(js).BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var parameters = new Dictionary<string, object?> { ["Value"] = "first", ["Disabled"] = false };
        var (_, id) = await renderer.MountAsync<CgMarkdownEditor>(parameters);

        await renderer.UpdateAsync(id, parameters);
        Assert.That(js.Calls, Is.EqualTo(new[] { "import", "create" }));
        parameters["Disabled"] = true;
        await renderer.UpdateAsync(id, parameters);
        parameters["Value"] = "second";
        await renderer.UpdateAsync(id, parameters);
        await renderer.UpdateAsync(id, parameters);
        Assert.That(js.Calls, Is.EqualTo(new[] { "import", "create", "setDisabled", "setValue" }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MarkdownSyncFailureStopsSubmissionAndAllowsRetry(bool disconnected)
    {
        var js = new RecordingJsRuntime
        {
            BeforeInvoke = method =>
            {
                if (method is "flush" or "flushEditors")
                {
                    if (disconnected) throw new JSDisconnectedException("test");
                    throw new TaskCanceledException();
                }
            }
        };
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<IJSRuntime>(js).BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (editor, root) = await renderer.MountAsync<CgMarkdownEditor>(new() { ["Value"] = "保留原文" });

        Assert.That(await renderer.Dispatcher.InvokeAsync(editor.TryFlushAsync), Is.False);
        Assert.That(renderer.Text(renderer.ChildId<CgAlert>(root)), Does.Contain("同步失败"));
        Assert.ThrowsAsync<InvalidOperationException>(() => CgMarkdownEditor.FlushAllAsync(js, default));
        js.BeforeInvoke = null;
        Assert.That(await renderer.Dispatcher.InvokeAsync(editor.TryFlushAsync), Is.True);
        Assert.That(editor.Value, Is.EqualTo("保留原文"));
        await CgMarkdownEditor.FlushAllAsync(js, default);
    }

    [Test]
    public async Task PrizeDialogShowsPendingStateWhenOpenedByReferenceAndWhenRefreshedByClick()
    {
        var api = DispatchProxy.Create<IExpoQueryService, ServiceProxy>();
        var next = new TaskCompletionSource<SdkResult<List<ExpoPrizeOverviewModel>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        ((ServiceProxy)(object)api).Handler = (method, _) =>
            method.Name == nameof(IExpoQueryService.GetUserPrizesAsync) ? next.Task : throw new NotSupportedException();
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton(api).AddSingleton<ICgToastService, CgToastService>()
            .AddSingleton<IJSRuntime, RecordingJsRuntime>().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (dialog, root) = await renderer.MountAsync<PrizesDialog>();
        var modal = renderer.ChildId<CgModal>(root);
        var opening = renderer.Dispatcher.InvokeAsync(dialog.OpenAsync);
        Assert.That(renderer.Text(modal), Does.Contain("加载中"));
        next.SetResult(SdkResult<List<ExpoPrizeOverviewModel>>.Ok([new() { AwardName = "奖品一" }]));
        await opening;
        Assert.That(renderer.Text(modal), Does.Contain("奖品一"));

        next = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var button = renderer.ChildIds<CgButton>(modal).Single(id => renderer.SubtreeText(id).Contains("刷新"));
        var refreshing = renderer.EventAsync(button, "onclick", new MouseEventArgs());
        Assert.That(renderer.Text(modal), Does.Contain("加载中"));
        Assert.That(renderer.Attribute(button, "disabled"), Is.EqualTo(true));
        next.SetResult(SdkResult<List<ExpoPrizeOverviewModel>>.Ok([]));
        await refreshing;
        Assert.That(renderer.Text(modal), Does.Contain("暂无奖品"));
        Assert.That(renderer.Text(modal), Does.Not.Contain("奖品一"));
        Assert.That(renderer.Attribute(button, "disabled"), Is.Not.EqualTo(true));
    }

    [Test]
    public async Task LotteryAnimationFailureStillShowsAssignedNumberWithoutRepeatingDraw()
    {
        var js = new RecordingJsRuntime
        {
            BeforeInvoke = method => { if (method == "roll") throw new JSException("test"); }
        };
        using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(js).BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (animation, root) = await renderer.MountAsync<LotteryAnimationCard>();
        await renderer.Dispatcher.InvokeAsync(() => animation.Roll(1234));
        Assert.That(renderer.Text(root), Does.Contain("1234"));
        js.BeforeInvoke = null;
        await renderer.Dispatcher.InvokeAsync(() => animation.Roll(5678));
        Assert.That(renderer.Text(root), Does.Not.Contain("1234"));
        Assert.That(js.Calls.Count(method => method == "roll"), Is.EqualTo(2));
    }

    [TestCase(null, null, null, null, null)]
    [TestCase("bad", "bad", " ", "bad", "bad")]
    [TestCase("-2", "1000", "", "Comments", "bad")]
    public void InvalidQueryValuesUseDefaults(string? page, string? size, string? search, string? sort, string? desc)
    {
        var state = UserCenterQueryState.GetTableState(page, size, search, sort, desc,
            ExamineSortField.PassedTime, ExamineSortField.Id, ExamineSortField.PassedTime, ExamineSortField.ApplyTime);
        Assert.That(state, Is.EqualTo(new CgDataTableRequest<ExamineSortField>(1, 10, ExamineSortField.PassedTime, true, null)));
    }

    [Test]
    public void QueryStatePreservesSearchAndSortAndValidatesTab()
    {
        var state = UserCenterQueryState.GetTableState("3", "20", "词条 & + #", "ApplyTime", "false",
            ExamineSortField.PassedTime, ExamineSortField.Id, ExamineSortField.PassedTime, ExamineSortField.ApplyTime);
        Assert.Multiple(() =>
        {
            Assert.That(state, Is.EqualTo(new CgDataTableRequest<ExamineSortField>(3, 20, ExamineSortField.ApplyTime, false, "词条 & + #")));
            Assert.That(UserCenterQueryState.GetTab("missing"), Is.EqualTo("overview"));
            Assert.That(UserCenterQueryState.GetTab("reviews"), Is.EqualTo("reviews"));
        });
    }

    [Test]
    public void TabLinksResetListStateAndTableChangesKeepEncodedSearchInHistory()
    {
        var navigation = new TestNavigation();
        var page = new UserCenterPage();
        typeof(UserCenterPage).GetProperty("NavigationManager", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, navigation);
        typeof(UserCenterPage).GetProperty("Tab")!.SetValue(page, "examines");
        var template = (string)typeof(UserCenterPage).GetMethod("GetTabHref", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null)!;
        var query = QueryHelpers.ParseQuery(new Uri(string.Format(template, "reviews")).Query);
        Assert.That(query.Keys, Is.EquivalentTo(new[] { "tab", "unrelated" }));
        Assert.That(query["tab"].ToString(), Is.EqualTo("reviews"));
        Assert.That(query["unrelated"].ToString(), Is.EqualTo("{keep}"));

        var state = new CgDataTableRequest<ExamineSortField>(2, 20, ExamineSortField.ApplyTime, false, "词条 & + #");
        typeof(UserCenterPage).GetMethod("SetTableState", BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(typeof(ExamineSortField)).Invoke(page, new object[] { state });
        query = QueryHelpers.ParseQuery(new Uri(navigation.Uri).Query);
        Assert.Multiple(() =>
        {
            Assert.That(query["search"].ToString(), Is.EqualTo(state.SearchText));
            Assert.That(query["sort"].ToString(), Is.EqualTo("ApplyTime"));
            Assert.That(query["desc"].ToString(), Is.EqualTo("False").IgnoreCase);
            Assert.That(query["page"].ToString(), Is.EqualTo("2"));
            Assert.That(navigation.LastReplace, Is.False);
        });

        var correctedState = state with { Page = 1 };
        typeof(UserCenterPage).GetMethod("SetCorrectedTableState", BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(typeof(ExamineSortField)).Invoke(page, new object[] { correctedState });
        Assert.Multiple(() =>
        {
            Assert.That(QueryHelpers.ParseQuery(new Uri(navigation.Uri).Query)["page"].ToString(), Is.EqualTo("1"));
            Assert.That(navigation.LastReplace, Is.True);
        });
    }

    [TestCase(2)]
    [TestCase(99)]
    public async Task OverviewRestoresAllThreePagesAndCorrectsPageAfterLastItemIsRead(int page)
    {
        var model = new UserContentCenterViewModel
        {
            UnReviewExamines = Enumerable.Range(1, 11).Select(i => new ExaminedNormalListModel { Id = i, RelatedName = $"未读{i}" }).ToList(),
            PendingExamines = Enumerable.Range(1, 11).Select(i => new ExaminedNormalListModel { Id = i, RelatedName = $"待审核{i}" }).ToList(),
            UnReviewEntries = Enumerable.Range(1, 11).Select(i => new EntryInforTipViewModel { Id = i, Name = $"最近编辑{i}" }).ToList(),
        };
        var query = DispatchProxy.Create<IExamineQueryService, ServiceProxy>();
        ((ServiceProxy)(object)query).Handler = (method, _) => method.Name switch
        {
            nameof(IExamineQueryService.GetUserContentCenterAsync) => Task.FromResult(SdkResult<UserContentCenterViewModel>.Ok(model)),
            nameof(IExamineQueryService.GetUserPendingDataAsync) => Task.FromResult(SdkResult<List<UserPendingDataModel>>.Ok([])),
            _ => throw new NotSupportedException(method.Name)
        };
        var command = DispatchProxy.Create<IExamineCommandService, ServiceProxy>();
        ((ServiceProxy)(object)command).Handler = (_, _) => Task.FromResult(SdkResult<bool>.Ok(true));
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton(query).AddSingleton(command)
            .AddSingleton<ICgToastService, CgToastService>()
            .AddSingleton<NavigationManager, TestNavigation>().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var corrected = new List<(int, int, int, int)>();
        var (_, root) = await renderer.MountAsync<UserContentOverview>(new Dictionary<string, object?>
        {
            ["UnReviewPage"] = page, ["PendingPage"] = page, ["EntryPage"] = page,
            ["PagesCorrected"] = EventCallback.Factory.Create<(int, int, int, int)>(corrected, value => corrected.Add(value)),
        });
        Assert.That(renderer.Text(root), Does.Contain("未读11").And.Not.Contain("未读10")
            .And.Contain("待审核11").And.Not.Contain("待审核10")
            .And.Contain("最近编辑11").And.Not.Contain("最近编辑10"));
        Assert.That(renderer.Attribute(root, "href")?.ToString(), Does.Contain("11"));
        Assert.That(corrected, Is.EqualTo(page == 99 ? new[] { (2, 2, 2, 1) } : Array.Empty<(int, int, int, int)>()));
        corrected.Clear();
        // Mark the only item on page 2 read via its row CgIconButton.
        var markReadButton = renderer.ChildIds<CgIconButton>(root)
            .Single(id => Equals(renderer.Attribute(id, "aria-label"), "标记已读"));
        await renderer.EventAsync(markReadButton, "onclick", new MouseEventArgs());
        Assert.That(model.UnReviewExamines.Count, Is.EqualTo(10));
        Assert.That(corrected, Is.EqualTo(new[] { (1, 2, 2, 1) }));
    }

    [TestCase("词", "")]
    [TestCase("不存在", "")]
    [TestCase("", "")]
    [TestCase("ITEM24", "Item24")]
    public async Task RestrictedInputKeepsDraftButNeverPublishesInvalidText(string input, string expected)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<AutoCompleteHost>();
        var component = renderer.ChildId<CgAutoComplete>(root);
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = input });
        Assert.Multiple(() =>
        {
            Assert.That(host.Value, Is.EqualTo(expected), "The bound model must already be safe before blur or submit.");
            Assert.That(renderer.Attribute(component, "value"), Is.EqualTo(input));
        });

        await renderer.Dispatcher.InvokeAsync(host.Redraw);
        Assert.That(renderer.Attribute(component, "value"), Is.EqualTo(input), "Parent rerenders must preserve the draft.");
        await renderer.EventAsync(component, "oncgfocusleave", new CgFocusLeaveEventArgs());
        Assert.That(renderer.Attribute(component, "value")?.ToString() ?? "", Is.EqualTo(expected));
        Assert.That(host.Value, Is.EqualTo(expected));
    }

    [Test]
    public async Task RemoteAutoCompleteConfirmsOnlyReturnedGamesAndClearsSelectionOnEdit()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<AutoCompleteHost>();
        await renderer.Dispatcher.InvokeAsync(() =>
        {
            host.Search = (query, _) => Task.FromResult<IReadOnlyList<string>>(
                query == "42" ? ["游戏 · #42"] : []);
            host.Redraw();
        });
        var component = renderer.ChildId<CgAutoComplete>(root);
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "42" });
        Assert.That(host.Value, Is.Empty);
        await renderer.EventAsync(component, "onkeydown", new KeyboardEventArgs { Key = "ArrowDown" });
        await renderer.EventAsync(component, "onkeydown", new KeyboardEventArgs { Key = "Enter" });
        Assert.That(host.Value, Is.EqualTo("游戏 · #42"));
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "未知" });
        Assert.That(host.Value, Is.Empty);
        await renderer.EventAsync(component, "oncgfocusleave", new CgFocusLeaveEventArgs());
        Assert.That(renderer.Attribute(component, "value")?.ToString() ?? "", Is.Empty);
    }

    [Test]
    public async Task MovingFocusToCandidateDoesNotClearSearchAndClickConfirmsIt()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<AutoCompleteHost>();
        var component = renderer.ChildId<CgAutoComplete>(root);
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "词" });
        await renderer.EventAsync(component, "oncgfocusleave", new CgFocusLeaveEventArgs { IsInternal = true });
        Assert.That(renderer.Attribute(component, "value"), Is.EqualTo("词"));
        await renderer.EventAsync(component, "onclick", new MouseEventArgs());
        Assert.That(host.Value, Is.EqualTo("词条"));
        Assert.That(renderer.Attribute(component, "value"), Is.EqualTo("词条"));
    }

    [Test]
    public async Task LoadingCandidatesDoesNotClearExistingValueAndFreeInputStillWorks()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<AutoCompleteHost>();
        var component = renderer.ChildId<CgAutoComplete>(root);
        await renderer.Dispatcher.InvokeAsync(() => { host.Items = []; host.Value = "尚未加载"; host.Redraw(); });
        await renderer.EventAsync(component, "oncgfocusleave", new CgFocusLeaveEventArgs());
        Assert.That(host.Value, Is.EqualTo("尚未加载"));
        await renderer.Dispatcher.InvokeAsync(() => { host.Restrict = false; host.Redraw(); });
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "任意文本" });
        await renderer.EventAsync(component, "oncgfocusleave", new CgFocusLeaveEventArgs());
        Assert.That(host.Value, Is.EqualTo("任意文本"));
    }

    [Test]
    public async Task TableRestoresExternalStateAndDoesNotReloadItsOwnEcho()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<TableHost>();
        var component = renderer.ChildId<CgDataTable<string, ExamineSortField>>(root);
        var original = host.State;
        Assert.That(host.Requests, Is.EqualTo(new[] { original }));

        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "新搜索" });
        Assert.Multiple(() =>
        {
            Assert.That(host.Requests.Count, Is.EqualTo(2), "Echoed State must not duplicate server queries.");
            Assert.That(host.State, Is.EqualTo(original with { Page = 1, SearchText = "新搜索" }));
        });
        await renderer.Dispatcher.InvokeAsync(() => { host.State = original; host.Redraw(); });
        Assert.That(host.Requests.Last(), Is.EqualTo(original), "Browser back must restore the entire query.");
        Assert.That(renderer.Attribute(component, "value"), Is.EqualTo("原搜索"));

        await renderer.EventAsync(component, "onclick", new MouseEventArgs());
        Assert.That(host.State, Is.EqualTo(original with { Page = 1, SortDesc = false }));
        var select = renderer.ChildId<CgSelect>(component);
        await renderer.EventAsync(select, "onclick", new MouseEventArgs());
        // Trigger, backdrop, then the 5/10/20/50 options.
        await renderer.EventAsync(select, "onclick", new MouseEventArgs(), 4);
        Assert.That(host.State.PageSize, Is.EqualTo(20));
        Assert.That(host.State.Page, Is.EqualTo(1));
    }

    [Test]
    public async Task UploadTablePreviewsSafeMediaOnDemandAndKeepsFullIdentifiers()
    {
        const string userId = "2ea906d0-e646-46ba-8d34-d43e82db9677";
        const string sha1 = "1234567890abcdef1234567890abcdef12345678";
        var records = new QueryResultModel<UploadRecordOverviewModel, DrawingBedUploadRecordSortField>
        {
            Items =
            [
                new() { Id = 4, Type = UploadFileType.Audio, Url = "javascript:void(0)" },
                new() { Id = 3, Type = UploadFileType.Audio, Url = "/sample.mp3", Duration = TimeSpan.FromSeconds(106), UserId = userId, Sha1 = sha1 },
                new() { Id = 2, Type = UploadFileType.Image, Url = "https://example.org/photo.png", Size = 4096 },
                new() { Id = 1, Type = (UploadFileType)99, Url = "/other" }
            ],
            Total = 4
        };
        var files = DispatchProxy.Create<IFileQueryService, ServiceProxy>();
        ((ServiceProxy)(object)files).Handler = (_, _) => Task.FromResult(
            SdkResult<QueryResultModel<UploadRecordOverviewModel, DrawingBedUploadRecordSortField>>.Ok(records));
        var js = DispatchProxy.Create<IJSRuntime, ServiceProxy>();
        ((ServiceProxy)(object)js).Handler = (_, _) => throw new InvalidOperationException("No browser during rendering.");
        using var services = new ServiceCollection().AddLogging().AddSingleton(files).AddSingleton(js).BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, root) = await renderer.MountAsync<AdminFilesPage>();
        var table = renderer.ChildId<CgDataTable<UploadRecordOverviewModel, DrawingBedUploadRecordSortField>>(root);
        var text = renderer.Text(table);

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Attributes(table, "src"), Is.EqualTo(new[] { "/sample.mp3", "https://example.org/photo.png" }));
            Assert.That(renderer.Attribute(table, "controls"), Is.Not.Null);
            Assert.That(renderer.Attribute(table, "preload"), Is.EqualTo("none"));
            Assert.That(text, Does.Contain("图片").And.Contain("音频").And.Contain("未知").And.Contain("暂无预览"));
            Assert.That(text, Does.Contain("00:01:46").And.Contain("4 KB").And.Contain(userId).And.Contain(sha1));
            Assert.That(renderer.Attributes(table, "commandfor"), Is.EquivalentTo(new[] { "upload-user-3", "upload-sha1-3" }));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlyOptedInTablesQueryAndRenderRowsDuringPrerender(bool prerender)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var calls = 0;
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Prerender"] = prerender,
            ["ChildContent"] = (RenderFragment)(builder =>
            {
                builder.OpenComponent<CgDataTableColumn<string, ExamineSortField>>(0);
                builder.AddAttribute(1, "Title", "名称");
                builder.AddAttribute(2, "Value", (Func<string, object?>)(item => item));
                builder.CloseComponent();
            }),
            ["OnServerQuery"] = (Func<CgDataTableRequest<ExamineSortField>, Task<CgDataTableResult<string>>>)(_ =>
            {
                calls++;
                return Task.FromResult(new CgDataTableResult<string>(["示例游戏"], 1));
            }),
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var table = await renderer.RenderComponentAsync<CgDataTable<string, ExamineSortField>>(parameters);
            return System.Net.WebUtility.HtmlDecode(table.ToHtmlString());
        });

        Assert.That(calls, Is.EqualTo(prerender ? 1 : 0));
        Assert.That(html, Does.Not.Contain("暂无数据").And.Not.Contain("共 0 条"));
        if (prerender)
            Assert.That(html, Does.Contain("示例游戏").And.Contain("共 1 条").And.Not.Contain("正在加载数据"));
        else
            Assert.That(html, Does.Contain("正在加载数据").And.Not.Contain("示例游戏"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ServerSortKeepsTheSortButtonMountedThroughLoadingAndEmptyResults(bool success)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<TableHost>();
        var table = renderer.ChildId<CgDataTable<string, ExamineSortField>>(root);
        var result = new TaskCompletionSource<CgDataTableResult<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Query = _ => result.Task;

        var sort = renderer.EventAsync(table, "onclick", new MouseEventArgs());
        var busy = renderer.Attribute(table, "aria-busy");
        var loading = renderer.Text(table);
        var sortButtonDuringLoad = renderer.Attribute(table, "aria-sort");
        result.SetResult(new CgDataTableResult<string>([], 0, success));
        await sort;

        Assert.That(busy, Is.EqualTo("true"));
        Assert.That(loading, Does.Contain("正在加载数据").And.Not.Contain("暂无数据"));
        Assert.That(renderer.Text(table), Does.Contain(success ? "暂无数据" : "数据加载失败"));
        Assert.That(renderer.Text(table), Does.Not.Contain(success ? "数据加载失败" : "暂无数据"));
        Assert.That(sortButtonDuringLoad, Is.EqualTo("ascending"));
        Assert.That(renderer.Attribute(table, "aria-busy"), Is.EqualTo("false"));
        Assert.That(renderer.Attribute(table, "aria-sort"), Is.EqualTo("ascending"));
        Assert.That(renderer.SortButtonInsertions, Is.EqualTo(1));
    }

    [Test]
    [SetCulture("th-TH")]
    public async Task LocalDateTimeIsFormattedAndCommittedWithoutReplacingTheInput()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        DateTime? value = new DateTime(2026, 11, 29, 8, 30, 5, 120);
        var parameters = new Dictionary<string, object?>
        {
            ["Type"] = "datetime-local",
            ["Value"] = value,
            ["ValueChanged"] = EventCallback.Factory.Create<DateTime?>(this, v => { value = v; }),
        };
        var (_, id) = await renderer.MountAsync<CgInput<DateTime?>>(parameters);
        Assert.That(renderer.Attribute(id, "value"), Is.EqualTo("2026-11-29T08:30:05.12"));
        var input = renderer.EventHandlerId(id, "oncginputcommit");

        await renderer.EventAsync(id, "oncginputcommit", new ChangeEventArgs { Value = "2026-11-30T09:15" });
        Assert.That(value, Is.EqualTo(new DateTime(2026, 11, 30, 9, 15, 0)));
        parameters["Value"] = value;
        await renderer.UpdateAsync(id, parameters);
        Assert.That(renderer.Attribute(id, "value"), Is.EqualTo("2026-11-30T09:15"));
        Assert.That(renderer.EventHandlerId(id, "oncginputcommit"), Is.EqualTo(input));
    }

    [Test]
    public async Task SelectRepairsItsActiveOptionWhenTheListShrinks()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        string? selected = null;
        var parameters = new Dictionary<string, object?>
        {
            ["Options"] = new Dictionary<string, string> { ["a"] = "A", ["b"] = "B", ["c"] = "C" },
            ["ValueChanged"] = EventCallback.Factory.Create<string?>(this, v => { selected = v; }),
        };
        var (_, id) = await renderer.MountAsync<CgSelect>(parameters);
        await renderer.EventAsync(id, "onkeydown", new KeyboardEventArgs { Key = "ArrowDown" });
        await renderer.EventAsync(id, "onkeydown", new KeyboardEventArgs { Key = "End" });
        Assert.That(renderer.Attribute(id, "aria-activedescendant"), Does.EndWith("-opt-2"));

        parameters["Options"] = new Dictionary<string, string> { ["a"] = "A" };
        await renderer.UpdateAsync(id, parameters);
        Assert.That(renderer.Attribute(id, "aria-activedescendant"), Does.EndWith("-opt-0"));
        await renderer.EventAsync(id, "onclick", new MouseEventArgs { Detail = 0 });
        Assert.That(selected, Is.EqualTo("a"));
    }

    [Test]
    public async Task AutoCompleteSupportsKeyboardNavigationAndClear()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<AutoCompleteHost>();
        var component = renderer.ChildId<CgAutoComplete>(root);

        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "Item2" });
        await renderer.EventAsync(component, "onkeydown", new KeyboardEventArgs { Key = "ArrowDown" });
        await renderer.EventAsync(component, "onkeydown", new KeyboardEventArgs { Key = "ArrowDown" });
        await renderer.EventAsync(component, "onkeydown", new KeyboardEventArgs { Key = "Enter" });
        Assert.That(host.Value, Is.EqualTo("Item20"));

        await renderer.EventAsync(component, "onclick", new MouseEventArgs());
        Assert.That(host.Value, Is.EqualTo(""));
    }

    [Test]
    public async Task CheckboxSwitchVariantEmitsSwitchRoleAndTogglesValue()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var toggled = false;
        var (_, id) = await renderer.MountAsync<CgCheckbox>(new Dictionary<string, object?>
        {
            ["Label"] = "名称同步",
            ["Variant"] = "switch",
            ["Value"] = false,
            ["ValueChanged"] = EventCallback.Factory.Create<bool>(this, v => { toggled = v; }),
        });

        Assert.That(renderer.Attribute(id, "role"), Is.EqualTo("switch"));
        await renderer.EventAsync(id, "onchange", new ChangeEventArgs { Value = true });
        Assert.That(toggled, Is.True);
    }

    [TestCase("soft", "cg-btn--soft")]
    [TestCase("soft-danger", "cg-btn--soft-danger")]
    [TestCase("text", "cg-btn--text")]
    public async Task ButtonRendersModernizedVariantClasses(string variant, string expectedClass)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, id) = await renderer.MountAsync<CgButton>(new Dictionary<string, object?>
        {
            ["Variant"] = variant,
        });

        Assert.That(renderer.Attribute(id, "class")?.ToString(), Does.Contain(expectedClass));
    }

    [Test]
    public async Task RelevanceListEditorAllowsRemoveWhenDisabledAndNotifies()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var items = new List<RelevancesModel> { new() { DisplayName = "旧标签" } };
        var changedCount = 0;
        var (_, id) = await renderer.MountAsync<CgRelevanceListEditor>(new Dictionary<string, object?>
        {
            ["Title"] = "标签列表",
            ["Items"] = items,
            ["Disabled"] = true,
            ["AllowRemoveWhenDisabled"] = true,
            ["OnItemsChanged"] = EventCallback.Factory.Create(this, () => { changedCount++; }),
        });

        // index 0 is add button (disabled), index 1 is remove button (enabled)
        await renderer.EventAsync(id, "onclick", new MouseEventArgs(), index: 0);
        Assert.That(items, Has.Count.EqualTo(1));

        await renderer.EventAsync(id, "onclick", new MouseEventArgs(), index: 1);
        Assert.Multiple(() =>
        {
            Assert.That(items, Is.Empty);
            Assert.That(changedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AvatarRendersSurrogateInitialAndFallbackSemantics()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, emojiId) = await renderer.MountAsync<CgAvatar>(new Dictionary<string, object?>
        {
            ["Name"] = "🎮玩家",
            ["Alt"] = "玩家头像",
        });

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Text(emojiId).Trim(), Is.EqualTo("🎮"));
            Assert.That(renderer.Attribute(emojiId, "role"), Is.EqualTo("img"));
            Assert.That(renderer.Attribute(emojiId, "aria-label"), Is.EqualTo("玩家头像"));
        });

        var (_, iconId) = await renderer.MountAsync<CgAvatar>(new Dictionary<string, object?>
        {
            ["Ring"] = true,
            ["Alt"] = "默认头像",
        });

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Attributes(iconId, "class").Select(v => v?.ToString()), Does.Contain("cg-avatar__fallback"));
            Assert.That(renderer.Attribute(iconId, "role"), Is.EqualTo("img"));
        });
    }

    [Test]
    public async Task TreeViewEmitsStringAriaExpandedAndStaticLeafSpan()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var items = new List<CgTreeView.CgTreeViewItem>
        {
            new()
            {
                Key = "root",
                Text = "根分类",
                Children = [new() { Key = "leaf", Text = "末级标签" }]
            }
        };

        var (_, id) = await renderer.MountAsync<CgTreeView>(new Dictionary<string, object?>
        {
            ["Items"] = items,
            ["Selectable"] = false,
        });

        Assert.That(renderer.Attribute(id, "aria-expanded"), Is.EqualTo("false"));

        // 展开根节点后，aria-expanded 应为 "true"，且不可选叶子节点渲染静态 span 类而非 button
        await renderer.EventAsync(id, "onclick", new MouseEventArgs(), index: 0);
        Assert.Multiple(() =>
        {
            Assert.That(renderer.Attributes(id, "aria-expanded").ToList(), Is.EqualTo(new object?[] { "true" }));
            Assert.That(renderer.Attributes(id, "class").Select(v => v?.ToString()), Does.Contain("cg-tree__text cg-tree__text--static"));
        });
    }

    [Test]
    public async Task ErrorStateSupportsHeadingLevelThreeAndScopedAlert()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, id) = await renderer.MountAsync<CgErrorState>(new Dictionary<string, object?>
        {
            ["Title"] = "区块加载失败",
            ["Message"] = "请稍后再试",
            ["HeadingLevel"] = 3,
        });

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Attributes(id, "role").ToList(), Is.EqualTo(new object?[] { "alert" }));
            Assert.That(renderer.SubtreeText(id), Does.Contain("区块加载失败").And.Contain("请稍后再试"));
        });
    }

    [Test]
    public async Task PageCorrectionNotifiesUrlOwnerAfterDataShrinks()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, _) = await renderer.MountAsync<TableHost>();
        host.Query = request => Task.FromResult(new CgDataTableResult<string>(["remaining"], 1));
        await renderer.Dispatcher.InvokeAsync(() => host.Table!.RefreshAsync());
        Assert.That(host.State.Page, Is.EqualTo(1));
        Assert.That(host.Requests.TakeLast(2).Select(r => r.Page), Is.EqualTo(new[] { 3, 1 }));
        Assert.That(host.Corrections.Select(c => c.Page), Is.EqualTo(new[] { 1 }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FailedQueryDoesNotRewriteTheSavedPageAndCanBeRetried(bool throws)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<TableHost>();
        var table = renderer.ChildId<CgDataTable<string, ExamineSortField>>(root);
        var requestsBeforeFailure = host.Requests.Count;

        host.Query = _ => throws
            ? throw new InvalidOperationException("Query failed")
            : Task.FromResult(new CgDataTableResult<string>([], 0, Success: false));
        await renderer.Dispatcher.InvokeAsync(() => host.Table!.RefreshAsync());

        Assert.Multiple(() =>
        {
            Assert.That(host.State.Page, Is.EqualTo(3));
            Assert.That(host.Corrections, Is.Empty);
            Assert.That(host.Requests.Count, Is.EqualTo(requestsBeforeFailure + 1));
            Assert.That(renderer.Text(table), Does.Contain("数据加载失败").And.Not.Contain("暂无数据"));
        });

        host.Query = _ => Task.FromResult(new CgDataTableResult<string>(["recovered"], 100));
        var retry = renderer.ChildId<CgButton>(table);
        Assert.That(renderer.Text(retry), Does.Contain("重试"));
        await renderer.EventAsync(retry, "onclick", new MouseEventArgs());
        Assert.That(host.Requests.Count, Is.EqualTo(requestsBeforeFailure + 2));
        Assert.That(host.Requests[^1], Is.EqualTo(host.Requests[^2]));
        Assert.That(renderer.Text(table), Does.Contain("recovered").And.Not.Contain("数据加载失败"));
    }

    [Test]
    public async Task ClientModeInitialPageCorrectionNotifiesStateOwner()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, _) = await renderer.MountAsync<TableHost>(new Dictionary<string, object?>
        {
            ["ClientMode"] = true,
        });

        Assert.Multiple(() =>
        {
            Assert.That(host.State.Page, Is.EqualTo(1));
            Assert.That(host.Corrections.Select(c => c.Page), Is.EqualTo(new[] { 1 }));
        });
    }

    [Test]
    public async Task ClientModeWaitsForColumnsBeforeCorrectingPage()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, _) = await renderer.MountAsync<TableHost>(new Dictionary<string, object?>
        {
            ["ClientMode"] = true,
            ["InitialState"] = new CgDataTableRequest<ExamineSortField>(2, 10, ExamineSortField.Id, true, "match"),
            ["ClientItems"] = Enumerable.Range(0, 20).Select(i => $"match-{i}").ToArray(),
        });

        Assert.Multiple(() =>
        {
            Assert.That(host.State.Page, Is.EqualTo(2));
            Assert.That(host.Corrections, Is.Empty);
        });
    }

    [Test]
    public async Task OlderSearchResultsCannotOverwriteNewerSearch()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<TableHost>();
        var component = renderer.ChildId<CgDataTable<string, ExamineSortField>>(root);
        var old = new TaskCompletionSource<CgDataTableResult<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Query = request => request.SearchText == "old" ? old.Task
            : Task.FromResult(new CgDataTableResult<string>(["new result"], 1));
        var first = renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "old" });
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "new" });
        old.SetResult(new CgDataTableResult<string>(["stale result"], 1));
        await first;
        Assert.That(renderer.Text(component), Does.Contain("new result").And.Not.Contain("stale result"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TablesWithoutExternalStateContinueToSearch(bool clientMode)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, root) = await renderer.MountAsync<TableHost>(new Dictionary<string, object?>
        {
            ["BindState"] = false, ["ClientMode"] = clientMode,
        });
        var component = renderer.ChildId<CgDataTable<string, ExamineSortField>>(root);
        await renderer.EventAsync(component, "oncginputcommit", new ChangeEventArgs { Value = "row" });
        Assert.That(renderer.Text(component), Does.Contain("row").And.Not.Contain("other"));
        if (!clientMode)
        {
            Assert.That(host.Requests.Last().SearchText, Is.EqualTo("row"));
            Assert.That(host.Requests.Last().Page, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task CgButtonRendersIconsAndLoadingState()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, id) = await renderer.MountAsync<CgButton>(new Dictionary<string, object?>
        {
            ["Icon"] = "mdiContentSaveOutline",
            ["TrailingIcon"] = "mdiOpenInNew",
            ["ChildContent"] = (RenderFragment)(b => b.AddContent(0, "保存并打开")),
        });

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Descendants<CgMdiIcon>(id).Select(i => i.Name),
                Is.EqualTo(new[] { "mdiContentSaveOutline", "mdiOpenInNew" }));
            Assert.That(renderer.Attribute(id, "aria-busy"), Is.Null);
            Assert.That(renderer.Attribute(id, "disabled"), Is.Not.EqualTo(true));
        });

        await renderer.UpdateAsync(id, new Dictionary<string, object?>
        {
            ["Icon"] = "mdiContentSaveOutline",
            ["TrailingIcon"] = "mdiOpenInNew",
            ["Loading"] = true,
            ["ChildContent"] = (RenderFragment)(b => b.AddContent(0, "保存并打开")),
        });

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Attribute(id, "aria-busy"), Is.EqualTo("true"));
            Assert.That(renderer.Attribute(id, "disabled"), Is.EqualTo(true));
            Assert.That(renderer.Descendants<CgProgressRing>(id).Count(), Is.EqualTo(1));
            Assert.That(renderer.Descendants<CgMdiIcon>(id).Select(i => i.Name),
                Is.EqualTo(new[] { "mdiOpenInNew" }));
        });
    }

    [Test]
    public async Task CgRatingClearableResetsActiveScoreToZero()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var emissions = new List<int>();
        var (_, id) = await renderer.MountAsync<CgRating>(new Dictionary<string, object?>
        {
            ["Label"] = "总评",
            ["Value"] = 7,
            ["Clearable"] = true,
            ["ValueChanged"] = EventCallback.Factory.Create<int>(emissions, v => emissions.Add(v)),
        });

        // Clicking active star 7 (0-based index 6) resets to 0.
        await renderer.EventAsync(id, "onclick", new MouseEventArgs(), index: 6);
        // Clicking star 4 (0-based index 3) selects 4.
        await renderer.EventAsync(id, "onclick", new MouseEventArgs(), index: 3);

        Assert.That(emissions, Is.EqualTo(new[] { 0, 4 }));
    }

    [Test]
    public async Task AdminCommandKeepsConfirmationLockedUntilTheRequestFinishes()
    {
        var commands = DispatchProxy.Create<IAdminCommandService, ServiceProxy>();
        var pending = new TaskCompletionSource<SdkResult<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        ((ServiceProxy)(object)commands).Handler = (method, _) =>
        {
            Assert.That(method.Name, Is.EqualTo(nameof(IAdminCommandService.RefreshSearchDataAsync)));
            calls++;
            return pending.Task;
        };
        using var services = new ServiceCollection().AddLogging().AddSingleton(commands)
            .AddSingleton<ICgToastService, CgToastService>().AddSingleton<IJSRuntime, RecordingJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, root) = await renderer.MountAsync<AdminToolsPage>();
        var tool = renderer.ChildIds<AdminToolCard>(root).First();
        await renderer.EventAsync(renderer.ChildId<CgButton>(tool), "onclick", new MouseEventArgs());
        var modal = renderer.ChildId<CgModal>(renderer.ChildId<CgConfirmDialog>(root));
        var actions = renderer.ChildIds<CgButton>(modal).ToArray();
        var execution = renderer.EventAsync(actions[1], "onclick", new MouseEventArgs());
        try
        {
            Assert.That(renderer.Descendants<CgModal>(root).Single().IsOpen, Is.True);
            Assert.That(renderer.Attribute(modal, "closedby"), Is.EqualTo("none"));
            Assert.That(renderer.Attribute(actions[1], "aria-busy"), Is.EqualTo("true"));
            await renderer.EventAsync(actions[0], "onclick", new MouseEventArgs());
            await renderer.EventAsync(actions[1], "onclick", new MouseEventArgs());
            Assert.That(calls, Is.EqualTo(1));
        }
        finally
        {
            pending.SetResult(SdkResult<bool>.Ok(true));
            await execution;
        }
        Assert.That(renderer.Descendants<CgModal>(root).Single().IsOpen, Is.False);
    }

    [Test]
    public async Task HideToggleKeepsLocalSuccessUntilTheExternalValueOrTargetChanges()
    {
        var commands = DispatchProxy.Create<IAdminCommandService, ServiceProxy>();
        ((ServiceProxy)(object)commands).Handler = (_, _) => Task.FromResult(SdkResult<bool>.Ok(true));
        using var services = new ServiceCollection().AddLogging().AddSingleton(commands)
            .AddSingleton<ICgToastService, CgToastService>().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, id) = await renderer.MountAsync<CgHideToggleButton>(new() { ["Id"] = 1L, ["IsHidden"] = false });
        await renderer.EventAsync(id, "onclick", new MouseEventArgs());
        await renderer.UpdateAsync(id, new() { ["Id"] = 1L, ["IsHidden"] = false });
        Assert.That(renderer.Attribute(id, "aria-pressed"), Is.EqualTo("true"));
        await renderer.UpdateAsync(id, new() { ["Id"] = 2L, ["IsHidden"] = false });
        Assert.That(renderer.Attribute(id, "aria-pressed"), Is.EqualTo("false"));
    }

    [Test]
    public async Task ExternalFilterResetsTableAndBoundStateWithOneQuery()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (host, _) = await renderer.MountAsync<TableHost>();
        var expected = host.State with { Page = 1 };
        host.Requests.Clear();
        await renderer.Dispatcher.InvokeAsync(host.Table!.RefreshFromFirstPageAsync);
        Assert.That(host.State, Is.EqualTo(expected));
        Assert.That(host.Requests, Is.EqualTo(new[] { expected }));
    }

    [Test]
    [SetCulture("fr-FR")]
    public async Task ProgressRingUsesSvgNumbersIndependentOfCulture()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, id) = await renderer.MountAsync<CgProgressRing>();
        Assert.That(renderer.Attribute(id, "r"), Is.EqualTo("22.5"));
        Assert.That(renderer.Attribute(id, "stroke-dasharray"), Does.Contain(".").And.Not.Contain(","));
    }

    [Test]
    public async Task VisitorCanOpenOnlyPublicRecordsWithoutOwnerActionsOrPrivateNotes()
    {
        static GameRecordItem Game(int id, bool hidden = false, bool visible = true) => new()
        {
            GameId = id, GameName = $"游戏{id}", GameImage = "/cover.png", GameBriefIntroduction = "游戏介绍",
            IsHidden = hidden, ShowPublicly = visible, PlayImpressions = "私人感想", Type = default,
            PlayDuration = 0, IsInSteam = false, IsDubbing = false, IsAiGenerated = false,
            MusicScore = 0, PaintScore = 0, ScriptScore = 0, ShowScore = 0, SystemScore = 0, CVScore = 0, TotalScore = 0
        };
        var query = DispatchProxy.Create<IPlayedGameQueryService, ServiceProxy>();
        ((ServiceProxy)(object)query).Handler = (method, _) => method.Name switch
        {
            nameof(IPlayedGameQueryService.GetUserGameRecordsAsync) => Task.FromResult(SdkResult<UserGameRecordsViewModel>.Ok(
                new() { Records = [Game(1), Game(2, hidden: true), Game(3, visible: false)] })),
            nameof(IPlayedGameQueryService.GetUserSteamInfoAsync) => Task.FromResult(SdkResult<IReadOnlyList<SteamUserInfoItem>>.Ok([])),
            _ => throw new NotSupportedException()
        };
        using var services = new ServiceCollection().AddLogging().AddSingleton(query)
            .AddSingleton(DispatchProxy.Create<ISpaceQueryService, ServiceProxy>())
            .AddSingleton(DispatchProxy.Create<IPlayedGameCommandService, ServiceProxy>())
            .AddSingleton<IJSRuntime, RecordingJsRuntime>().AddSingleton<ICgToastService, CgToastService>()
            .BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);
        var (_, root) = await renderer.MountAsync<SpaceGameRecordSection>(new() { ["UserId"] = "42" });
        var list = renderer.ChildId<SpaceGameRecordList>(root);
        var card = renderer.ChildId<SpaceGameRecordItem>(list);
        Assert.That(renderer.SubtreeText(card), Does.Contain("游戏1"));
        await renderer.EventAsync(card, "onclick", new MouseEventArgs());
        Assert.That(renderer.SubtreeText(list), Does.Contain("游戏介绍").And.Contain("查看词条详情")
            .And.Not.Contain("私人感想").And.Not.Contain("编辑游玩记录"));
    }

    [Test]
    public async Task CgConfirmDialogInvokesCancelAndConfirmCallbacks()
    {
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton<IJSRuntime, RecordingJsRuntime>().BuildServiceProvider();
        await using var renderer = new ComponentRenderer(services);

        var canceled = 0;
        var confirmed = 0;
        var openStates = new List<bool>();

        var (_, id) = await renderer.MountAsync<CgConfirmDialog>(new Dictionary<string, object?>
        {
            ["IsOpen"] = true,
            ["Variant"] = "danger",
            ["Title"] = "删除项目",
            ["Message"] = "此操作不可撤销",
            ["ConfirmText"] = "确认删除",
            ["OnCancel"] = EventCallback.Factory.Create(this, () => canceled++),
            ["OnConfirm"] = EventCallback.Factory.Create(this, () => confirmed++),
            ["IsOpenChanged"] = EventCallback.Factory.Create<bool>(openStates, v => openStates.Add(v)),
        });

        var modal = renderer.ChildId<CgModal>(id);
        var buttons = renderer.ChildIds<CgButton>(modal).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(renderer.SubtreeText(modal), Does.Contain("删除项目").And.Contain("此操作不可撤销"));
            Assert.That(buttons.Count, Is.EqualTo(2));
            Assert.That(renderer.Attribute(buttons[0], "autofocus"), Is.EqualTo(true));
        });

        await renderer.EventAsync(buttons[0], "onclick", new MouseEventArgs());
        Assert.Multiple(() =>
        {
            Assert.That(canceled, Is.EqualTo(1));
            Assert.That(confirmed, Is.Zero);
            Assert.That(openStates, Is.EqualTo(new[] { false }));
        });

        await renderer.UpdateAsync(id, new Dictionary<string, object?>
        {
            ["IsOpen"] = true,
            ["Variant"] = "danger",
            ["Title"] = "删除项目",
            ["Message"] = "此操作不可撤销",
            ["ConfirmText"] = "确认删除",
            ["OnCancel"] = EventCallback.Factory.Create(this, () => canceled++),
            ["OnConfirm"] = EventCallback.Factory.Create(this, () => confirmed++),
            ["IsOpenChanged"] = EventCallback.Factory.Create<bool>(openStates, v => openStates.Add(v)),
        });

        var confirmBtn = renderer.ChildIds<CgButton>(modal).Single(b => renderer.SubtreeText(b).Contains("确认删除"));
        await renderer.EventAsync(confirmBtn, "onclick", new MouseEventArgs());
        Assert.Multiple(() =>
        {
            Assert.That(confirmed, Is.EqualTo(1));
            Assert.That(openStates, Is.EqualTo(new[] { false, false }));
        });
    }

    [Test]
    public void CommentLeadingImagesSplitsAndComposesOnlyLeadingImages()
    {
        var (images, body) = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Split(
            "![](https://image.cngal.org/a.jpg)\n![图二](https://image.cngal.org/b.png)\n\n正文内容\n![](https://image.cngal.org/c.jpg)");

        Assert.Multiple(() =>
        {
            Assert.That(images.Count, Is.EqualTo(2));
            Assert.That(images[0].Url, Is.EqualTo("https://image.cngal.org/a.jpg"));
            Assert.That(images[1].Alt, Is.EqualTo("图二"));
            Assert.That(images[1].Url, Is.EqualTo("https://image.cngal.org/b.png"));
            Assert.That(body, Is.EqualTo("正文内容\n![](https://image.cngal.org/c.jpg)"));
        });

        var composed = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Compose(images, body);
        Assert.That(composed, Is.EqualTo("![](https://image.cngal.org/a.jpg)\n![图二](https://image.cngal.org/b.png)\n\n正文内容\n![](https://image.cngal.org/c.jpg)"));

        var (onlyImg, emptyBody) = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Split("![](https://image.cngal.org/only.jpg)");
        Assert.Multiple(() =>
        {
            Assert.That(onlyImg.Count, Is.EqualTo(1));
            Assert.That(emptyBody, Is.Empty);
            Assert.That(CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Compose(onlyImg, emptyBody),
                Is.EqualTo("![](https://image.cngal.org/only.jpg)"));
        });

        var (rejected, untouched) = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Split("![](javascript:alert(1))\nhello");
        Assert.Multiple(() =>
        {
            Assert.That(rejected, Is.Empty);
            Assert.That(untouched, Is.EqualTo("![](javascript:alert(1))\nhello"));
        });

        var (parenImages, parenBody) = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Split(
            "![](https://example.org/a(b).png)\n\n    code");
        Assert.Multiple(() =>
        {
            Assert.That(parenImages.Count, Is.EqualTo(1));
            Assert.That(parenImages[0].Url, Is.EqualTo("https://example.org/a(b).png"));
            Assert.That(parenBody, Is.EqualTo("    code"));
        });

        var (unbalancedImages, unbalancedBody) = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Split(
            "![](https://example.org/a(b.png)\nhello");
        Assert.Multiple(() =>
        {
            Assert.That(unbalancedImages, Is.Empty);
            Assert.That(unbalancedBody, Is.EqualTo("![](https://example.org/a(b.png)\nhello"));
        });

        var (escapedImages, escapedBody) = CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Split(
            @"![](https://example.org/a\(b\).png)" + "\nhi");
        Assert.Multiple(() =>
        {
            Assert.That(escapedImages.Count, Is.EqualTo(1));
            Assert.That(escapedImages[0].Url, Is.EqualTo(@"https://example.org/a\(b\).png"));
            Assert.That(escapedImages[0].PreviewUrl, Is.EqualTo("https://example.org/a(b).png"));
            Assert.That(escapedBody, Is.EqualTo("hi"));
            Assert.That(CnGalWebSite.MainSite.Shared.Components.Features.Comment.CommentLeadingImages.Compose(escapedImages, escapedBody),
                Is.EqualTo(@"![](https://example.org/a\(b\).png)" + "\n\nhi"));
        });
    }

    public sealed class AutoCompleteHost : ComponentBase
    {
        public string Value = "词条";
        public bool Restrict = true;
        public Func<string, CancellationToken, Task<IReadOnlyList<string>>>? Search;
        public IEnumerable<string> Items = Enumerable.Range(0, 30).Select(i => $"Item{i}").Append("词条");
        public void Redraw() => StateHasChanged();
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<CgAutoComplete>(0);
            builder.AddAttribute(1, "Value", Value);
            builder.AddAttribute(2, "Items", Items);
            builder.AddAttribute(3, "RestrictToItems", Restrict);
            builder.AddAttribute(4, "ValueChanged", EventCallback.Factory.Create<string?>(this, value => Value = value ?? ""));
            builder.AddAttribute(5, "SearchAsync", Search);
            builder.CloseComponent();
        }
    }

    public sealed class TableHost : ComponentBase
    {
        [Parameter] public bool BindState { get; set; } = true;
        [Parameter] public bool ClientMode { get; set; }
        [Parameter] public IReadOnlyList<string>? ClientItems { get; set; }
        [Parameter] public CgDataTableRequest<ExamineSortField>? InitialState { get; set; }
        public CgDataTableRequest<ExamineSortField> State = new(3, 10, ExamineSortField.Id, true, "原搜索");
        public readonly List<CgDataTableRequest<ExamineSortField>> Requests = [];
        public readonly List<CgDataTableRequest<ExamineSortField>> Corrections = [];
        public Func<CgDataTableRequest<ExamineSortField>, Task<CgDataTableResult<string>>> Query =
            _ => Task.FromResult(new CgDataTableResult<string>(["row"], 100));
        public CgDataTable<string, ExamineSortField>? Table;
        protected override void OnInitialized()
        {
            if (InitialState is not null)
            {
                State = InitialState;
            }
        }
        public void Redraw() => StateHasChanged();
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<CgDataTable<string, ExamineSortField>>(0);
            if (BindState)
            {
                builder.AddAttribute(1, "State", State);
                builder.AddAttribute(2, "StateChanged", EventCallback.Factory.Create<CgDataTableRequest<ExamineSortField>>(this, state => State = state));
                builder.AddAttribute(3, "StateCorrected", EventCallback.Factory.Create<CgDataTableRequest<ExamineSortField>>(this, state =>
                {
                    State = state;
                    Corrections.Add(state);
                }));
            }
            if (ClientMode)
            {
                builder.AddAttribute(4, "Items", ClientItems ?? new[] { "row", "other" });
            }
            else
            {
                builder.AddAttribute(4, "OnServerQuery", (Func<CgDataTableRequest<ExamineSortField>, Task<CgDataTableResult<string>>>)(request =>
                {
                    Requests.Add(request);
                    return Query(request);
                }));
            }
            builder.AddAttribute(5, "ChildContent", (RenderFragment)(columns =>
            {
                columns.OpenComponent<CgDataTableColumn<string, ExamineSortField>>(0);
                columns.AddAttribute(1, "SortField", ExamineSortField.Id);
                columns.AddAttribute(2, "Value", (Func<string, object?>)(item => item));
                columns.CloseComponent();
            }));
            builder.AddComponentReferenceCapture(6, instance => Table = (CgDataTable<string, ExamineSortField>)instance);
            builder.CloseComponent();
        }
    }

    [Test]
    public async Task LegacyKanban_StorageFailureDoesNotEscapeEventHandlers()
    {
        var storage = DispatchProxy.Create<Blazored.LocalStorage.ILocalStorageService, ServiceProxy>();
        ((ServiceProxy)storage).Handler = (_, _) => throw new JSException("quota");
        var safeStorage = new Kanban.Services.KanbanStorage(storage,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Kanban.Services.KanbanStorage>.Instance);
        using var events = new Kanban.Services.Events.EventService(safeStorage, null!, null!,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Kanban.Services.Events.EventService>.Instance,
            new TestNavigation(), null!);
        events.EventGroup.CustomEvents.Add(new() { Name = "test" });
        await events.TriggerCustomEventAsync("test");
        Assert.That(events.EventGroup.CustomEvents.Single().LastTriggerTime, Is.GreaterThan(DateTime.MinValue));
    }

    [Test]
    public async Task LegacyKanban_DoesNotOverwriteUnreadableSettings()
    {
        var storage = DispatchProxy.Create<Blazored.LocalStorage.ILocalStorageService, ServiceProxy>();
        var writes = 0;
        ((ServiceProxy)storage).Handler = (method, _) =>
        {
            if (method.Name == "GetItemAsync") throw new JSException("blocked");
            writes++;
            return ValueTask.CompletedTask;
        };
        var safeStorage = new Kanban.Services.KanbanStorage(storage,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Kanban.Services.KanbanStorage>.Instance);
        Assert.That(await safeStorage.GetItemAsync<string>("settings"), Is.Null);
        await safeStorage.SetItemAsync("settings", "defaults");
        Assert.That(writes, Is.Zero);
        await safeStorage.SetItemAsync("events", "updated");
        Assert.That(writes, Is.EqualTo(1));
    }

    public class ServiceProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler = (_, _) => throw new NotSupportedException();
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
    }

    private sealed class TestNavigation : NavigationManager
    {
        public bool LastReplace;
        public TestNavigation() => Initialize("https://test.example/", "https://test.example/usercenter?tab=examines&page=3&pageSize=20&search=old&sort=Id&desc=true&unReviewPage=2&pendingPage=3&entryPage=4&unrelated=%7Bkeep%7D");
        protected override void NavigateToCore(string uri, bool forceLoad) => NavigateToCore(uri, new NavigationOptions { ForceLoad = forceLoad });
        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            LastReplace = options.ReplaceHistoryEntry;
            Uri = ToAbsoluteUri(uri).ToString();
            NotifyLocationChanged(false);
        }
    }

    private sealed class ComponentRenderer : Renderer
    {
        public ComponentRenderer(IServiceProvider services) : base(services, services.GetRequiredService<ILoggerFactory>())
        {
            if (services.GetService<IJSRuntime>() is { } js)
                ElementReferenceContext = new WebElementReferenceContext(js);
        }

        protected override RendererInfo RendererInfo { get; } = new("Test", isInteractive: true);
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        protected override IComponent ResolveComponentForRenderMode(Type type, int? parent, IComponentActivator activator, IComponentRenderMode mode)
            => activator.CreateInstance(type);
        public int SortButtonInsertions { get; private set; }
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch)
        {
            var frames = renderBatch.ReferenceFrames;
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames.Array[i];
                if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == "class"
                    && Equals(frame.AttributeValue, "cg-datatable__sort-btn"))
                {
                    SortButtonInsertions++;
                }
            }
            return Task.CompletedTask;
        }
        protected override void HandleException(Exception exception) => throw new InvalidOperationException("Component render failed", exception);
        public Task<(T Component, int Id)> MountAsync<T>(Dictionary<string, object?>? parameters = null) where T : IComponent => Dispatcher.InvokeAsync(async () =>
        {
            var component = (T)InstantiateComponent(typeof(T));
            var id = AssignRootComponentId(component);
            await RenderRootComponentAsync(id, ParameterView.FromDictionary(parameters ?? new()));
            return (component, id);
        });
        private RenderTreeFrame[] Frames(int id)
        {
            var frames = GetCurrentRenderTreeFrames(id);
            return frames.Array.Take(frames.Count).ToArray();
        }
        public string SubtreeText(int id) => Text(id) + string.Concat(Frames(id)
            .Where(frame => frame.FrameType == RenderTreeFrameType.Component)
            .Select(frame => SubtreeText(frame.ComponentId)));
        public IEnumerable<T> Descendants<T>(int id) where T : IComponent
        {
            foreach (var frame in Frames(id).Where(f => f.FrameType == RenderTreeFrameType.Component))
            {
                if (frame.Component is T match) yield return match;
                foreach (var child in Descendants<T>(frame.ComponentId)) yield return child;
            }
        }
        public IEnumerable<int> ChildIds<T>(int id) => Frames(id)
            .Where(frame => frame.FrameType == RenderTreeFrameType.Component && frame.ComponentType == typeof(T))
            .Select(frame => frame.ComponentId);
        public int ChildId<T>(int id) => ChildIds<T>(id).Single();
        public IEnumerable<object?> Attributes(int id, string name) => Frames(id)
            .Where(frame => frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == name)
            .Select(frame => frame.AttributeValue);
        public object? Attribute(int id, string name) => Attributes(id, name).FirstOrDefault();
        public string Text(int id) => string.Join(" ", Frames(id)
            .Where(frame => frame.FrameType is RenderTreeFrameType.Text or RenderTreeFrameType.Markup)
            .Select(frame => frame.FrameType == RenderTreeFrameType.Markup ? frame.MarkupContent : frame.TextContent));
        public Task UpdateAsync(int id, Dictionary<string, object?> parameters) =>
            Dispatcher.InvokeAsync(() => RenderRootComponentAsync(id, ParameterView.FromDictionary(parameters)));
        public ulong EventHandlerId(int id, string name, int index = 0) =>
            Frames(id).Where(frame => frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == name).ElementAt(index).AttributeEventHandlerId;
        public Task EventAsync(int id, string name, EventArgs args, int index = 0) =>
            Dispatcher.InvokeAsync(() => DispatchEventAsync(EventHandlerId(id, name, index), null, args));
    }
}
#pragma warning restore BL0006
