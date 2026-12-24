using Blazored.LocalStorage;
using CnGalWebSite.Core.Services;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DrawingBed.Helper.Services;
using CnGalWebSite.Expo.Components;
using CnGalWebSite.Expo.Extensions;
using CnGalWebSite.Expo.Oidc;
using CnGalWebSite.Expo.Services;
using CnGalWebSite.HealthCheck.Extensions;
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using Masa.Blazor;
using Masa.Blazor.Presets;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

const string CNGAL_OIDC_SCHEME = "cngal";

var builder = WebApplication.CreateBuilder(args);

// 服务端有界令牌缓存与 OIDC/Cookie 事件
builder.Services.AddSingleton<ExpoTokenCache>();
builder.Services.AddTransient<ExpoOidcEvents>();
builder.Services.AddTransient<ExpoCookieEvents>();

// 默认采用 Cookie 认证，挑战与登出使用 OIDC
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = CNGAL_OIDC_SCHEME;
    options.DefaultSignOutScheme = CNGAL_OIDC_SCHEME;
})
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.EventsType = typeof(ExpoCookieEvents);
    })
    .AddOpenIdConnect(CNGAL_OIDC_SCHEME, oidcOptions =>
    {
        oidcOptions.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        oidcOptions.Authority = builder.Configuration["Authority"];
        oidcOptions.ClientId = builder.Configuration["ClientId"];
        oidcOptions.ClientSecret = builder.Configuration["ClientSecret"];
        oidcOptions.ResponseType = OpenIdConnectResponseType.Code;

        oidcOptions.Scope.Add("openid");
        oidcOptions.Scope.Add("role");
        oidcOptions.Scope.Add("offline_access");
        oidcOptions.Scope.Add("TaskAPI");
        oidcOptions.Scope.Add("FileAPI");
        oidcOptions.Scope.Add("CnGalAPI");

        oidcOptions.MapInboundClaims = false;
        // access/refresh token 存入有界服务端缓存，仅由 ExpoOidcEvents 在 Cookie 中保存 id_token
        oidcOptions.SaveTokens = false;
        oidcOptions.TokenValidationParameters.NameClaimType = JwtRegisteredClaimNames.Name;
        oidcOptions.TokenValidationParameters.RoleClaimType = "role";
        oidcOptions.EventsType = typeof(ExpoOidcEvents);
    });

// 使用 Duende.AccessTokenManagement v4 管理 Blazor Server 令牌与自动续期
builder.Services.AddOpenIdConnectAccessTokenManagement(options =>
{
    options.ChallengeScheme = Scheme.Parse(CNGAL_OIDC_SCHEME);
});
builder.Services.AddBlazorServerAccessTokenManagement<BoundedMemoryUserTokenStore>();

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents().AddHubOptions(options =>
    {
        options.MaximumReceiveMessageSize = null;
        options.EnableDetailedErrors = true;
    });

// 命名 API 传输客户端（兼顾 FileUploadService 长耗时上传，非幂等写与上传绝不盲目重试）
builder.Services.AddHttpClient(HttpService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(120);
});

// Masa Blazor 组件库
builder.Services.AddMasaBlazor(options =>
{
    options.ConfigureTheme(s =>
    {
        s.Themes.Light.Primary = "#e135b9";
        s.Themes.Light.Secondary = "#75565b";
        s.Themes.Light.Error = "#ba1a1a";
    });
    options.Locale = new Locale("zh-CN", "en-US");
    options.ConfigureSsr(options =>
    {
        options.Bar = 64;
        options.Footer = 36;
    });
    options.Defaults = new Dictionary<string, IDictionary<string, object>>()
    {
        {
            PopupComponents.SNACKBAR, new Dictionary<string, object>()
            {
                { nameof(PEnqueuedSnackbars.Closeable), true },
                { nameof(PEnqueuedSnackbars.Position), SnackPosition.BottomRight },
                { nameof(PEnqueuedSnackbars.Text), true },
                { nameof(PEnqueuedSnackbars.Elevation), new StringNumber(2) },
                { nameof(PEnqueuedSnackbars.MaxCount), 5 },
                { nameof(PEnqueuedSnackbars.Timeout), 5000 },
            }
        }
    };
});

// 添加状态检查
builder.Services.AddHealthChecks();

// http 服务
builder.Services.AddScoped<CnGalWebSite.Components.Services.CircuitAuthenticationState>();
builder.Services.AddScoped<IHttpService, HttpService>();

// 查询服务
builder.Services.AddScoped<IQueryService, QueryService>();

// 文件上传服务
CnGalWebSite.DrawingBed.Helper.Configuration.ImageApiOptionsExtensions.AddImageApiOptions(builder.Services);
builder.Services.AddScoped<IFileUploadService, FileUploadService>();

// 本地化
builder.Services.AddLocalization();

// 添加真实 IP
builder.Services.AddCnGalProxyHeaders();

// 本地储存
builder.Services.AddBlazoredLocalStorage();

var app = builder.Build();

// HSTS 需要先获取反向代理转发的请求协议。
app.UseCnGalProxyHeaders(forceHttps: !app.Environment.IsDevelopment());

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// 添加状态检查终结点
app.UseCnGalHealthChecks();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapGroup("/authentication").MapLoginAndLogout();

app.Run();
