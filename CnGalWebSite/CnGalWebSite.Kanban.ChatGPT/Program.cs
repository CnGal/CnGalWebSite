using CnGalWebSite.Core.Extensions;
using CnGalWebSite.EventBus.Extensions;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Reflection;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// 使用原生 JSON 控制台日志，替代单控制台输出的 NLog
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-dd HH:mm:ss.fff ";
});

// 添加后台任务
builder.Services.AddHostedService<Worker>();

// 添加事件总线
builder.Services.AddEventBus();

// 添加用户机密
builder.Configuration.AddUserSecrets(Assembly.GetExecutingAssembly(), true);

// 添加强类型配置
builder.Services.AddKanbanChatGptConfiguration();

// 添加内存缓存
builder.Services.AddMemoryCache();

// 添加用户个性化服务
builder.Services.AddUserProfileServices();

// 按约定注册服务
builder.Services.AddServicesByConvention(
    Assembly.GetExecutingAssembly(),
    c => (c.Name.EndsWith("Service") || c.Name.EndsWith("Provider")) && c.Name.StartsWith("Background") == false,
    ServiceLifetime.Singleton);

// 添加HTTP客户端工厂（避免单例 HttpClient 共享 Authorization 头导致凭据泄漏）
builder.Services.AddHttpClient();

using IHost host = builder.Build();

host.Run();
