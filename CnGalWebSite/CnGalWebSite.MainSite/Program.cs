using CnGalWebSite.HealthCheck.Models;
using CnGalWebSite.MainSite.Components;
using CnGalWebSite.MainSite.Shared;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.SDK.MainSite.AspNet.Extensions;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Components.Server.Circuits;
using CnGalWebSite.MainSite.Services;

var builder = WebApplication.CreateBuilder(args);
var apiBaseAddress = builder.Configuration["MainSiteApi:BaseAddress"];
var imageApiBaseAddress = builder.Configuration["ImageApi:BaseAddress"];
var taskApiBaseAddress = builder.Configuration["MainSiteApi:TaskApiPath"];

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        // 将真实异常信息发送到客户端浏览器控制台
        options.DetailedErrors = true;
    });
// 增大 SignalR 消息上限，避免 Blazor 渲染批次过大导致断连循环
// 默认 32KB 不足以承载页面初始渲染，提升至 512KB
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 512 * 1024; // 512 KB
});

builder.Services.AddMainSiteOidcAuthentication(builder.Configuration);
builder.Services.AddMainSiteSdk(apiBaseAddress!, imageApiBaseAddress!, taskApiBaseAddress!);
builder.Services.AddMainSiteSharedServices();
builder.Services.AddHttpContextAccessor();
//添加状态检查
builder.Services.AddHealthChecks();
builder.Services.AddScoped<CircuitHandler, IdleCircuitHandler>();
builder.Services.AddScoped<CircuitHandler, KanbanEventCircuitHandler>();

var app = builder.Build();
//设置请求来源
if (!app.Environment.IsDevelopment())
{
    app.Use((context, next) =>
    {
        context.Request.Scheme = "https";
        return next();
    });
}
// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.

}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

// 拒绝 Content-Type 为空或不合法的 POST 请求，防止 Blazor SSR antiforgery 解析表单时崩溃
// 排除 /_blazor（SignalR）等非页面端点
app.Use(async (context, next) =>
{
    if (HttpMethods.IsPost(context.Request.Method)
        && !context.Request.Path.StartsWithSegments("/_blazor")
        && string.IsNullOrWhiteSpace(context.Request.ContentType))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    await next();
});

//转发Ip
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});


//添加状态检查终结点
app.UseHealthChecks("/healthz", ServiceStatus.Options);

// 低风险安全响应头：不涉及 iframe 嵌入、CSP 与 HSTS，避免影响现有功能
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers.TryAdd("X-Content-Type-Options", "nosniff");
        headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
        headers.TryAdd("Permissions-Policy", "camera=(), geolocation=(), microphone=()");
        if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
        {
            headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin-allow-popups");
        }
        return Task.CompletedTask;
    });
    await next();
});

// Only audited anonymous static routes may be shared by a CDN.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
        {
            var page = context.RequestServices.GetRequiredService<PageResponseState>();
            if (page.FailureStatusCode is { } status && context.Response.StatusCode == 200)
                context.Response.StatusCode = status;
            context.Response.Headers.CacheControl = PublicHtmlCachePolicy.CanShare(context)
                ? "public, s-maxage=300, max-age=0, must-revalidate"
                : "private, no-store";
            context.Response.Headers.Remove("Pragma");
        }
        return Task.CompletedTask;
    });
    await next();
});

// Register the cache callback first so it sees cookies added by authentication's OnStarting callback.
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapMainSiteAuthenticationEndpoints();
app.MapRazorComponents<App>()
    .AddAdditionalAssemblies(typeof(AssemblyMarker).Assembly)
    .AddInteractiveServerRenderMode()
    .DisableAntiforgery();

app.Run();
