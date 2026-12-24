using CnGalWebSite.APIServer.Application.BackgroundTasks;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.News;
using CnGalWebSite.APIServer.Application.Mcp;
using CnGalWebSite.APIServer.Application.Search;
using CnGalWebSite.APIServer.Application.Search.Meilisearch;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.Extentions;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.Backend.Common.Authentication;
using CnGalWebSite.Backend.Common.EntityFramework;
using CnGalWebSite.Backend.Common.Swagger;
using CnGalWebSite.Core.Configuration;
using CnGalWebSite.Core.Extensions;
using CnGalWebSite.Core.Helpers;
using CnGalWebSite.Core.Services;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DrawingBed.Helper.Services;
using CnGalWebSite.HealthCheck.Extensions;
using CnGalWebSite.Helper.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Rewrite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using CnGalWebSite.EventBus.Extensions;
using CnGalWebSite.APIServer.Application.Tasks;

namespace CnGalWebSite.APIServer
{
    public class Startup
    {
        public IConfiguration Configuration { get; }
        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        // This method gets called by the runtime. Use this method to add services to the container.
        // For more information on how to configure your application, visit https://go.microsoft.com/fwlink/?LinkID=398940
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddApiConfiguration();
            services.AddSingleton(provider =>
            {
                var options = provider.GetRequiredService<IOptions<ExpoTicketOptions>>()
                    .GetOptional(ExpoTicketOptions.SectionName);
                return new TicketIdEncryption(options.EncryptionKey, options.AllowLegacyFallback);
            });
            services.AddScoped<McpService>();
            services.AddScoped<CnGalWebSite.APIServer.Application.Examines.RecordHistoryService>();
            services.AddScoped<CnGalWebSite.APIServer.Application.Examines.EditRecordUnitOfWork>();
            services.AddMcpServer().WithHttpTransport(options => options.Stateless = true).WithTools<McpTools>();
            services.AddProblemDetails();
            services.AddExceptionHandler<ConfigurationExceptionHandler>();
            services.AddConfiguredMeilisearch();
            services.AddSingleton<AiContentCache>();
            //添加数据库连接池
            services.AddDbContextPool<AppDbContext>((provider, options) =>
            {
                var invalidation = new AiContentCacheInvalidation(provider.GetRequiredService<AiContentCache>());
                options.AddInterceptors(invalidation, invalidation.CreateCommitInterceptor());
                var connection = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Default;
                options.UseCnGalMySql(connection);
            });

            //配置Json
            services.AddControllersWithViews()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.Converters.Add(new DateTimeConverterUsingDateTimeParse());
                    options.JsonSerializerOptions.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
                    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                });

            //设置Json格式化配置
            ToolHelper.options.Converters.Add(new DateTimeConverterUsingDateTimeParse());
            ToolHelper.options.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
            ToolHelper.options.Converters.Add(new JsonStringEnumConverter());

            //按约定注册服务到依赖注入容器
            services.AddServicesByConvention(
                typeof(Startup).Assembly,
                c => c.Name.EndsWith("Service") || c.Name.EndsWith("Provider"),
                ServiceLifetime.Scoped);
            //依赖注入辅助类
            services.AddScoped<IAppHelper, AppHelper>();
            services.AddScoped<IRSSHelper, RSSHelper>();
            //添加HTTP请求
            services.AddHttpClient();
            services.AddHttpClient("backupArchive")
                .ConfigurePrimaryHttpMessageHandler(() => new System.Net.Http.SocketsHttpHandler
                {
                    // BaseAddress 已指定中转；重定向由备份服务限制目标并重新经过中转。
                    UseProxy = false,
                    UseCookies = false,
                    AllowAutoRedirect = false,
                    ConnectTimeout = TimeSpan.FromSeconds(10)
                });
            services.AddScoped<IHttpService, HttpService>();
            //添加搜索服务
            services.AddScoped<ISearchHelper, MeilisearchHelper>();
            //依赖注入仓储
            services.AddTransient(typeof(IRepository<,>), typeof(RepositoryBase<,>));
            //添加文件上传服务
            services.AddScoped<IFileUploadService, FileUploadService>();
            //添加Query
            services.AddScoped<IQueryService, QueryService>();
            //添加内存缓存
            services.AddMemoryCache();

            //注册Swagger生成器，定义一个或多个Swagger文件
            services.AddCnGalSwagger("CnGal资料站 - 主站 API", Assembly.GetExecutingAssembly());

            //添加OpenId 身份验证与授权范围
            services.AddCnGalJwtBearer("CnGalAPI");
            services.AddOptions<JwtBearerOptions>("Bearer")
                .Configure<IOptions<JwtAuthorityOptions>>((options, authority) =>
                    options.Authority = authority.Value.Authority);

            //添加 MailKit 发送邮件
            services.AddConfiguredMailKit();
            //事件总线
            services.AddEventBus();
            //添加后台定时任务
            services.AddHostedService<BackgroundTask>();
            services.AddSingleton<IBackgroundTaskService, BackgroundTaskService>();
            //添加真实IP
            services.AddCnGalProxyHeaders();
            //添加HttpContext服务
            services.AddHttpContextAccessor();

            //添加状态检查
            services.AddHealthChecks().AddDbContextCheck<AppDbContext>("DbContext");
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
                app.UseDeveloperExceptionPage();

            app.UseExceptionHandler(new ExceptionHandlerOptions
            {
                // 保留 .NET 10 之前的行为：已处理的配置异常仍输出框架诊断信息，便于运行维护。
                SuppressDiagnosticsCallback = _ => false
            });

            //添加真实IP中间件
            app.UseCnGalProxyHeaders();
            //添加静态文件中间件
            app.UseStaticFiles();
            //启用中间件Swagger
            app.UseCnGalSwagger();

            //添加状态检查终结点
            app.UseCnGalHealthChecks(useJsonResponse: false);

            //添加路由中间件
            app.UseRouting();

            //跨域策略
            app.UseCnGalCors();

            //添加身份验证中间件
            app.UseAuthentication();

            //添加账户中间件
            app.UseAuthorization();

            //添加终结点
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapMcp("/mcp").AllowAnonymous();
                endpoints.MapControllers()
                    .RequireAuthorization("ApiScope");
            });
        }
    }
}
