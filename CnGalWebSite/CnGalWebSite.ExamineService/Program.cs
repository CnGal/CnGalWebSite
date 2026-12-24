using CnGalWebSite.EamineService;
using CnGalWebSite.EamineService.Services.SensitiveWords;
using CnGalWebSite.EventBus.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Reflection;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// 添加后台任务
builder.Services.AddHostedService<Worker>();

// 添加事件总线
builder.Services.AddEventBus();

// 添加用户机密
builder.Configuration.AddUserSecrets(Assembly.GetExecutingAssembly(), true);

// 显式注册敏感词服务
builder.Services.AddSingleton<ISensitiveWordService, SensitiveWordService>();

using IHost host = builder.Build();

host.Run();
