using CnGalWebSite.MainSite.Shared;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Extensions;

// Local browser fixture. No production auth, database or upstream API access.
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5168").UseStaticWebAssets();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<ICurrentUserAccessor, FixtureUser>();
const string api = "http://127.0.0.1:5361/";
builder.Services.AddMainSiteSdkCore(api, api, api);
builder.Services.AddScoped(typeof(CnGalWebSite.SDK.MainSite.Services.Toolbox.IToolboxLocalRepository<>),
    typeof(CnGalWebSite.SDK.MainSite.AspNet.Services.Toolbox.ToolboxLocalRepository<>));
builder.Services.AddMainSiteSharedServices();
builder.Services.AddHttpContextAccessor();
var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<EditorHost.App>().AddInteractiveServerRenderMode();
app.Run();

sealed class FixtureUser : ICurrentUserAccessor
{
    public string GetCurrentUserId() => "editor-test";
}
