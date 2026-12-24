// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.


using IdentityServer4;
using CnGalWebSite.IdentityServer.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Components.Authorization;
using System.Net.Http;
using CnGalWebSite.Core.Extensions;
using CnGalWebSite.Core.Services;
using CnGalWebSite.IdentityServer.Services.Messages;
using NewCngal.CustomMiddlewares;
using CnGalWebSite.APIServer.DataReositories;
using System;
using CnGalWebSite.Backend.Common.EntityFramework;
using CnGalWebSite.Backend.Common.Swagger;
using CnGalWebSite.HealthCheck.Extensions;
using CnGalWebSite.IdentityServer.Models.DataModels.Account;
using System.Reflection;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using IdentityServer4.EntityFramework.DbContexts;
using IdentityServer4.EntityFramework.Mappers;
using System.Linq;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.IdentityServer.Services;

namespace CnGalWebSite.IdentityServer
{
    public class Startup
    {
        public IWebHostEnvironment Environment { get; }
        public IConfiguration Configuration { get; }

        public Startup(IWebHostEnvironment environment, IConfiguration configuration)
        {
            Environment = environment;
            Configuration = configuration;
        }

        public void ConfigureServices(IServiceCollection services)
        {
            //设置地址
            Config.IdsSSR = Configuration["IdsSSR"];
            Config.IdsWASM = Configuration["IdsWASM"];
            Config.SSR = Configuration["SSR"];
            Config.WASM = Configuration["WASM"];
            //添加状态检查
            services.AddHealthChecks().AddDbContextCheck<ApplicationDbContext>("DbContext");
            //MVC
            services.AddControllersWithViews();

            //添加数据库
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseCnGalMySql(Configuration["DefaultDBConnection"]));

            //依赖注入仓储
            services.AddTransient(typeof(IRepository<,,>), typeof(RepositoryBase<,,>));
            //添加Query
            services.AddScoped<IQueryService, QueryService>();
            //添加 MailKit 异步邮件发送服务
            services.AddScoped<IEmailSender, SmtpEmailSender>();

            //注册极验配置
            Services.Geetest.GeetestOptionsValidation.AddGeetestOptions(services);

            //按约定注册服务到依赖注入容器
            services.AddServicesByConvention(
                typeof(Startup).Assembly,
                c => c.Name.EndsWith("Service") || c.Name.EndsWith("Provider"),
                ServiceLifetime.Scoped);

            //账户设置
            services.Configure<IdentityOptions>(options =>
            {
                //密码格式要求
                options.Password.RequiredLength = 8;
                options.Password.RequiredUniqueChars = 6;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                //用户名
                options.User.AllowedUserNameCharacters = null;
                //唯一电子邮箱
                options.User.RequireUniqueEmail = true;
                //账户锁定
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            });

            //添加HTTP客户端（极验验证短超时且禁止重试）
            services.AddHttpClient();
            services.AddHttpClient("geetest", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(10);
            });

            //为本地 API 启用令牌验证
            services.AddLocalApiAuthentication();

            services.AddIdentity<ApplicationUser, ApplicationRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddErrorDescriber<CustomIdentityErrorDescriber>()
                .AddDefaultTokenProviders();
            //查找当前程序集
            var migrationsAssembly = typeof(Startup).GetTypeInfo().Assembly.GetName().Name;
            //添加IdentityServer
            var builder = services.AddIdentityServer(options =>
            {
                options.Events.RaiseErrorEvents = true;
                options.Events.RaiseInformationEvents = true;
                options.Events.RaiseFailureEvents = true;
                options.Events.RaiseSuccessEvents = true;

                // see https://identityserver4.readthedocs.io/en/latest/topics/resources.html
                options.EmitStaticAudienceClaim = true;

                //添加本地API到发现文档
                options.Discovery.CustomEntries.Add("local_api", "~/api");
            })
                .AddConfigurationStore(options =>
                {
                    options.ConfigureDbContext = b => b.UseCnGalMySql(Configuration["DefaultDBConnection"], useSplitQuery: false, migrationsAssembly: migrationsAssembly);
                })
                .AddOperationalStore(options =>
                {
                    options.ConfigureDbContext = b => b.UseCnGalMySql(Configuration["DefaultDBConnection"], useSplitQuery: false, migrationsAssembly: migrationsAssembly);
                })
                .AddAspNetIdentity<ApplicationUser>();
            //.AddProfileService<ImplicitProfileService>();

            //设置证书
            if (string.IsNullOrWhiteSpace(Configuration["CertPath"]) || string.IsNullOrWhiteSpace(Configuration["CertPassword"]))
            {
                builder.AddDeveloperSigningCredential();
            }
            else
            {
                builder.AddSigningCredential(X509CertificateLoader.LoadPkcs12FromFile(Configuration["CertPath"], Configuration["CertPassword"]));
            }


            services.AddAuthentication()
                .AddGitHub(options =>
                {
                    options.SignInScheme = IdentityServerConstants.ExternalCookieAuthenticationScheme;
                    options.ClientId = Configuration["GitHubClientId"];
                    options.ClientSecret = Configuration["GitHubClientSecret"];
                })
                .AddQQ(options =>
                {
                    options.SignInScheme = IdentityServerConstants.ExternalCookieAuthenticationScheme;
                    options.ClientId = Configuration["QQClientId"];
                    options.ClientSecret = Configuration["QQClientSecret"];
                })
                .AddGitee(options =>
                {
                    options.SignInScheme = IdentityServerConstants.ExternalCookieAuthenticationScheme;
                    options.ClientId = Configuration["GiteeClientId"];
                    options.ClientSecret = Configuration["GiteeClientSecret"];
                });

            //注册Swagger生成器，定义一个或多个Swagger文件
            services.AddCnGalSwagger("CnGal资料站 - 开放平台 API", Assembly.GetExecutingAssembly());

            //添加真实IP
            services.AddCnGalProxyHeaders();

        }

        public void Configure(IApplicationBuilder app)
        {
            _ = Environment.IsDevelopment() ? app.UseDeveloperExceptionPage() : app.UseExceptionHandler("/Error");

            //设置请求来源与转发Ip
            app.UseCnGalProxyHeaders(forceHttps: !Environment.IsDevelopment());

            app.UseStaticFiles();
            //启用中间件Swagger
            app.UseCnGalSwagger("CnGal API V1");
            //添加状态检查终结点
            app.UseCnGalHealthChecks(useJsonResponse: false);

            app.UseRouting();
            //跨域策略
            app.UseCnGalCors();
            app.UseIdentityServer();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapDefaultControllerRoute();
            });
        }
    }
}
