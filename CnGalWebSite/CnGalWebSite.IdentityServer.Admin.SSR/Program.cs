using CnGalWebSite.Core.Services;
using CnGalWebSite.HealthCheck.Extensions;
using CnGalWebSite.IdentityServer.Admin.Shared.Extensions;
using CnGalWebSite.IdentityServer.Admin.Shared.Options;
using CnGalWebSite.IdentityServer.Admin.Shared.Services;
using CnGalWebSite.IdentityServer.Admin.SSR.Plumbing;
using CnGalWebSite.IdentityServer.Admin.SSR.Services;
using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

// 判断是否 SSR
StaticOptions.IsSSR = StaticOptions.PreSetIsSSR == null ? true : StaticOptions.PreSetIsSSR.Value;
// 覆盖默认 api 地址
if (!string.IsNullOrWhiteSpace(builder.Configuration["IdsApiUrl"]))
{
    StaticOptions.IdsApiUrl = builder.Configuration["IdsApiUrl"];
}

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();

// 自定义服务
builder.Services.AddScoped<CnGalWebSite.Components.Services.CircuitAuthenticationState>();
builder.Services.AddScoped<IHttpService, HttpService>();
// 令牌储存
builder.Services.AddSingleton<ITokenStoreService, TokenStoreService>();
builder.Services.AddScoped<INavigationService, NavigationService>();

// 添加 Ids 管理后台
builder.Services.AddIdentityServerAdmin();

// 使用 Duende.AccessTokenManagement v4 管理 Blazor Server 令牌与自动续期
builder.Services.AddOpenIdConnectAccessTokenManagement(options =>
{
    options.ChallengeScheme = Scheme.Parse("cngal");
});
builder.Services.AddBlazorServerAccessTokenManagement<ServerSideTokenStore>();

// 后端 API 与 TokenStore 命名传输客户端（短耗时无盲目重试）
builder.Services.AddHttpClient(HttpService.HttpClientName, client =>
{
    if (!string.IsNullOrWhiteSpace(builder.Configuration["IdsApiUrl"]))
    {
        client.BaseAddress = new Uri(builder.Configuration["IdsApiUrl"]);
    }

    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHttpClient(TokenStoreService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// 注册 Cookie 与 OIDC 事件
builder.Services.AddTransient<CookieEvents>();
builder.Services.AddTransient<OidcEvents>();

// 默认采用 cookie 认证方案，添加 oidc 认证方案
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = "cookies";
    options.DefaultChallengeScheme = "cngal";
    options.DefaultSignOutScheme = "cngal";
})
    .AddCookie("cookies", options =>
    {
        options.Cookie.Name = "__Host-blazor";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.EventsType = typeof(CookieEvents);
    })
    .AddOpenIdConnect("cngal", options =>
    {
        options.Authority = builder.Configuration["Authority"];
        options.ClientId = builder.Configuration["ClientId"];
        options.ClientSecret = builder.Configuration["ClientSecret"];

        options.ResponseType = "code";
        options.ResponseMode = "query";

        options.MapInboundClaims = false;
        // access/refresh token 存入服务端 IUserTokenStore，仅由 OidcEvents 将 id_token 写入 Cookie
        options.SaveTokens = false;
        options.RequireHttpsMetadata = false;
        options.GetClaimsFromUserInfoEndpoint = true;

        options.Scope.Add("openid");
        options.Scope.Add("role");
        options.Scope.Add("IdentityServerApi");
        options.Scope.Add("offline_access");

        options.TokenValidationParameters.RoleClaimType = "role";
        options.TokenValidationParameters.NameClaimType = "name";
        options.EventsType = typeof(OidcEvents);
    });

// 添加状态检查与反向代理头
builder.Services.AddHealthChecks();
builder.Services.AddCnGalProxyHeaders();

var app = builder.Build();

app.UseCnGalProxyHeaders(forceHttps: !app.Environment.IsDevelopment());

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseCookiePolicy();
app.UseStaticFiles();

// 保持原有纯文本 /healthz 响应格式
app.UseCnGalHealthChecks(useJsonResponse: false);

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultControllerRoute();
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

app.Run();
