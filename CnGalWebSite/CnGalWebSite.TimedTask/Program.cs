using CnGalWebSite.Backend.Common.Authentication;
using CnGalWebSite.Backend.Common.EntityFramework;
using CnGalWebSite.Backend.Common.Swagger;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.EventBus.Extensions;
using CnGalWebSite.HealthCheck.Extensions;
using CnGalWebSite.TimedTask.DataReositories;
using CnGalWebSite.TimedTask.Extentions;
using CnGalWebSite.TimedTask.Infrastructure;
using CnGalWebSite.TimedTask.Services;
using System.Reflection;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
//添加数据库连接池
builder.Services.AddDbContextPool<AppDbContext>(options =>
    options.UseCnGalMySql(builder.Configuration["DefaultDBConnection"]));

builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new DateTimeConverterUsingDateTimeParse());
    options.JsonSerializerOptions.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

//注册Swagger生成器，定义一个或多个Swagger文件
builder.Services.AddCnGalSwagger("CnGal资料站 - 定时任务 API", Assembly.GetExecutingAssembly());
builder.Services.AddHttpClient();
//添加自定义服务
builder.Services.AddScoped<IQueryService, QueryService>();
builder.Services.AddScoped<ITimedTaskService, TimedTaskService>();
builder.Services.AddEventBus();
//添加后台定时任务
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<BackgroundTask>();
//注入HttpContext
builder.Services.AddHttpContextAccessor();
//添加状态检查
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("DbContext");
//依赖注入仓储
builder.Services.AddTransient(typeof(IRepository<,>), typeof(RepositoryBase<,>));
//添加OpenId 身份验证与授权范围
builder.Services.AddCnGalJwtBearer("TaskAPI", builder.Configuration["Authority"]);

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseCnGalSwagger();
app.UseCnGalCors();

//添加状态检查终结点
app.UseCnGalHealthChecks();

//添加身份验证中间件
app.UseAuthentication();

//添加账户中间件
app.UseAuthorization();

app.MapControllers().RequireAuthorization("ApiScope");

app.Run();
