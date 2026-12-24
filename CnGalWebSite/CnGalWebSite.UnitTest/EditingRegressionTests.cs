using System.Reflection;
using System.Security.Claims;
using CnGalWebSite.Core.Services;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Commodities;
using CnGalWebSite.DataModel.ViewModel.Favorites;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.MainSite.Shared.Pages.Admin;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.Shared.MasaComponent.PC.Comments;
using CnGalWebSite.Shared.MasaComponent.PC.Home.Anniversaries.Ratings;
using CnGalWebSite.Shared.MasaComponent.Shared.Editors.Buttons;
using CnGalWebSite.Shared.Pages.Normal.Space;
using CnGalWebSite.Shared.Service;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using ArticleCard = CnGalWebSite.Shared.MasaComponent.PC.Articles.MainInforCard;
using FolderCard = CnGalWebSite.Shared.MasaComponent.PC.FavoriteFolders.MainCard;
using FolderInfo = CnGalWebSite.Shared.MasaComponent.PC.FavoriteFolders.BasicInforCard;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class EditingRegressionTests
{
    [TestCase("A&B+#3")]
    [TestCase("名字 / 100%?x=1&Name=另一个")]
    [TestCase(" ")]
    [TestCase(null)]
    public async Task CreateEntryLinkPreservesSearchTerm(string? name)
    {
        using var services = Services().BuildServiceProvider();
        await using var renderer = new BindingRenderer(services);
        await renderer.MountAsync<NotFoundJudgableCard>(new() { ["GameName"] = name });

        var uri = new Uri(new Uri("https://test.invalid/"), renderer.Href);
        Assert.That(uri.AbsolutePath, Is.EqualTo("/entries/establishentry"));
        Assert.That(uri.Fragment, Is.Empty);
        if (string.IsNullOrWhiteSpace(name))
        {
            Assert.That(uri.Query, Is.Empty);
            return;
        }

        var query = QueryHelpers.ParseQuery(uri.Query);
        Assert.That(query, Has.Count.EqualTo(1));
        Assert.That(query["Name"].ToArray(), Is.EqualTo(new[] { name }));
    }

    [TestCase(true, false, false, Operation.EditArticleMain, "editmain")]
    [TestCase(false, true, false, Operation.EditArticleMainPage, "editmainpage")]
    [TestCase(false, false, true, Operation.EditArticleRelevanes, "editrelevances")]
    [TestCase(true, true, true, Operation.EditArticleMainPage, "editmainpage")]
    public async Task ArticleReeditTargetsAPendingSection(bool main, bool body, bool links, Operation operation, string route)
    {
        var model = new ArticleViewModel
        {
            Id = 42,
            MainState = main ? EditState.Preview : EditState.Normal,
            MainPageState = body ? EditState.Preview : EditState.Normal,
            RelevancesState = links ? EditState.Preview : EditState.Normal
        };
        using var services = Services().BuildServiceProvider();
        await using var renderer = new BindingRenderer(services);
        await renderer.MountAsync<ArticleCard>(new() { ["Model"] = model });
        var button = renderer.Parameters[typeof(RevokeButton)];
        Assert.That(button["Url"], Is.EqualTo($"/articles/{route}/42"));
        Assert.That(button["ExamineType"], Is.EqualTo(operation));
    }

    [TestCase(typeof(FolderCard))]
    [TestCase(typeof(FolderInfo))]
    public async Task BothFolderActionsTargetTheFolderEditor(Type card)
    {
        using var services = Services().BuildServiceProvider();
        await using var renderer = new BindingRenderer(services);
        await renderer.MountAsync(card, new() { ["Model"] = new FavoriteFolderViewModel { Id = 42, MainState = EditState.Preview } });
        var button = renderer.Parameters[typeof(RevokeButton)];
        Assert.That(button["Url"], Is.EqualTo("/space/EditSpaceFavoriteObjects?FolderId=42"));
        Assert.That(button["ExamineType"], Is.EqualTo(Operation.EditFavoriteFolderMain));
    }

    [TestCase(false, false, true, false)]
    [TestCase(true, false, true, true)]
    [TestCase(false, true, true, true)]
    [TestCase(true, false, false, true)]
    public async Task SpaceCommentsUseTheOwnersSettingsAndCurrentIdentity(bool owner, bool admin, bool open, bool canDelete)
    {
        using var services = SpaceServices(admin, _ => Task.FromResult(new PersonalSpaceViewModel
        {
            Id = "space", IsCurrentUser = owner, CanComment = open
        }));
        await using var renderer = new BindingRenderer(services);
        await renderer.MountAsync<EditSpaceComments>(new() { ["Id"] = "space" });
        var comments = renderer.Parameters[typeof(CommentTip)];
        Assert.That(comments["ObjectId"], Is.EqualTo("space"));
        Assert.That(comments["CanComment"], Is.EqualTo(open));
        Assert.That(comments["CanDeleted"], Is.EqualTo(canDelete));
    }

    [Test]
    public async Task AnonymousSpaceAccessDoesNotLoadCommentsEvenDuringServerRendering()
    {
        var requests = 0;
        using var services = SpaceServices(false, _ =>
        {
            requests++;
            return Task.FromResult(new PersonalSpaceViewModel { Id = "space", CanComment = true });
        }, authenticated: false);
        await using var renderer = new BindingRenderer(services);
        await renderer.MountAsync<EditSpaceComments>(new() { ["Id"] = "space" });
        Assert.That(requests, Is.Zero);
        Assert.That(renderer.Parameters.ContainsKey(typeof(CommentTip)), Is.False);
    }

    [Test]
    public async Task LateSpaceResponseCannotGrantDeleteOnAnotherSpace()
    {
        var previous = new TaskCompletionSource<PersonalSpaceViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var services = SpaceServices(false, url => url.EndsWith("/mine", StringComparison.Ordinal)
            ? previous.Task : Task.FromResult(new PersonalSpaceViewModel { Id = "other", CanComment = true }));
        await using var renderer = new BindingRenderer(services);
        var pending = renderer.MountAsync<EditSpaceComments>(new() { ["Id"] = "mine" });
        var next = renderer.UpdateAsync(new() { ["Id"] = "other" });
        previous.SetResult(new() { Id = "mine", IsCurrentUser = true, CanComment = true });
        await Task.WhenAll(pending, next);

        var comments = renderer.Parameters[typeof(CommentTip)];
        Assert.That(comments["ObjectId"], Is.EqualTo("other"));
        Assert.That(comments["CanDeleted"], Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ImportFinishesOnceAndReportsFailuresWhenNavigatingAway(bool leavePage)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new List<CommodityCodeEditModel>();
        async Task<SdkResult<bool>> Submit(CommodityCodeEditModel model, CancellationToken token)
        {
            if (model.Code == "B")
            {
                started.TrySetResult();
                await release.Task.WaitAsync(token);
            }
            completed.Add(model);
            return model.Code == "B" ? SdkResult<bool>.Fail("duplicate", "重复") : SdkResult<bool>.Ok(true);
        }
        var toast = new CgToastService();
        using var services = Services()
            .AddSingleton<ICgToastService>(toast)
            .AddSingleton(Proxy<IAdminQueryService>())
            .AddSingleton(Proxy<IAdminCommandService>((_, args) => Submit((CommodityCodeEditModel)args[0]!, (CancellationToken)args[1]!)))
            .BuildServiceProvider();
        await using var renderer = new BindingRenderer(services);
        var page = await renderer.MountAsync<AdminCommoditiesPage>(new());
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var input = page.GetType().GetField("_importCodes", flags)!;
        input.SetValue(page, "A\r\n B \n\nC");
        Task Import() => renderer.Dispatcher.InvokeAsync(() =>
            (Task)page.GetType().GetMethod("ImportCodesAsync", flags)!.Invoke(page, null)!);
        var pending = Import();
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            page.GetType().GetField("_importCount", flags)!.SetValue(page, 99);
            await Import().WaitAsync(TimeSpan.FromSeconds(5));
            if (leavePage) await renderer.UnmountAsync();
        }
        finally { release.TrySetResult(); }
        await pending;

        Assert.That(completed.Select(x => x.Code), Is.EqualTo(new[] { "A", "B", "C" }));
        Assert.That(completed.Select(x => x.Count), Is.All.EqualTo(1));
        var message = toast.DrainPending().Single();
        Assert.That(message.Title, Does.Contain("成功 2 条，失败 1 条"));
        Assert.That(message.Variant, Is.EqualTo("warning"));
        if (!leavePage) Assert.That(input.GetValue(page), Is.EqualTo("B"));
    }

    private static IServiceCollection Services() => new ServiceCollection().AddLogging()
        .AddSingleton<NavigationManager, Navigation>().AddSingleton(Proxy<IDataCacheService>());

    private static ServiceProvider SpaceServices(bool admin, Func<string, Task<PersonalSpaceViewModel>> get, bool authenticated = true)
    {
        var identity = authenticated ? new ClaimsIdentity("test") : new ClaimsIdentity();
        if (admin) identity.AddClaim(new Claim(ClaimTypes.Role, "Admin"));
        return Services().AddCascadingValue(_ => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity))))
            .AddSingleton(Proxy<IHttpService>((_, args) => get((string)args[0]!))).BuildServiceProvider();
    }

    private sealed class Navigation : NavigationManager
    {
        public Navigation() => Initialize("https://test.invalid/", "https://test.invalid/");
    }

    private static T Proxy<T>(Func<MethodInfo, object?[], object?>? call = null) where T : class
    {
        var proxy = DispatchProxy.Create<T, ServiceProxy>();
        ((ServiceProxy)(object)proxy).Call = call;
        return proxy;
    }

    public class ServiceProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[], object?>? Call { get; set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Call?.Invoke(method!, args!);
    }

    // Render the real page and capture its child bindings without starting JS or network requests.
#pragma warning disable BL0006
    private sealed class BindingRenderer(IServiceProvider services)
        : Renderer(services, services.GetRequiredService<ILoggerFactory>(), new ChildActivator())
    {
        private int _id;
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        public Dictionary<Type, IReadOnlyDictionary<string, object?>> Parameters { get; } = [];
        public string? Href { get; private set; }
        protected override void HandleException(Exception ex) => throw new InvalidOperationException("Render failed", ex);
        protected override IComponent ResolveComponentForRenderMode(Type type, int? parent, IComponentActivator activator, IComponentRenderMode mode)
            => activator.CreateInstance(type);
        protected override Task UpdateDisplayAsync(in RenderBatch batch)
        {
            var frames = batch.ReferenceFrames;
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames.Array[i];
                if (frame.FrameType == RenderTreeFrameType.Component && frame.Component is Child child)
                    Parameters[frame.ComponentType] = child.Parameters;
                if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == "href")
                    Href = frame.AttributeValue?.ToString();
            }
            return Task.CompletedTask;
        }
        public Task<IComponent> MountAsync<T>(Dictionary<string, object?> values) where T : IComponent => MountAsync(typeof(T), values);
        public Task<IComponent> MountAsync(Type type, Dictionary<string, object?> values) => Dispatcher.InvokeAsync(async () =>
        {
            var component = InstantiateComponent(type);
            _id = AssignRootComponentId(component);
            await RenderRootComponentAsync(_id, ParameterView.FromDictionary(values));
            return component;
        });
        public Task UpdateAsync(Dictionary<string, object?> values) => Dispatcher.InvokeAsync(() => RenderRootComponentAsync(_id, ParameterView.FromDictionary(values)));
        public Task UnmountAsync() => Dispatcher.InvokeAsync(() => RemoveRootComponent(_id));

        private sealed class ChildActivator : IComponentActivator
        {
            private bool _rootCreated;
            public IComponent CreateInstance(Type type)
            {
                if (_rootCreated) return new Child();
                _rootCreated = true;
                return (IComponent)Activator.CreateInstance(type)!;
            }
        }

        private sealed class Child : IComponent
        {
            private RenderHandle _handle;
            public IReadOnlyDictionary<string, object?> Parameters { get; private set; } = null!;
            public void Attach(RenderHandle renderHandle) => _handle = renderHandle;
            public Task SetParametersAsync(ParameterView parameters)
            {
                Parameters = parameters.ToDictionary();
                if (parameters.TryGetValue<RenderFragment>("ChildContent", out var content)) _handle.Render(content);
                return Task.CompletedTask;
            }
        }
    }
#pragma warning restore BL0006
}
