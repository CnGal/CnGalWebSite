using Autofac.Core;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DrawingBed.DataReositories;
using CnGalWebSite.DrawingBed.Infrastructure;
using CnGalWebSite.DrawingBed.Services;
using CnGalWebSite.HealthCheck.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Filters;
using System.Reflection;
using CnGalWebSite.DrawingBed.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDrawingBedConfiguration();

// Add services to the container.

//添加数据库连接池
builder.Services.AddDbContextPool<AppDbContext>((provider, options) =>
{
    var connection = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Default;
    options.UseMySql(connection, ServerVersion.AutoDetect(connection),
        o =>
        {
            //全局配置查询拆分模式
            o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
            // 在查询中使用表达式包装集合
            o.UseParameterizedCollectionMode(ParameterTranslationMode.Constant);
        });
});

builder.Services.AddControllers();
var permitLimit = builder.Configuration.GetValue("UploadRateLimit:PermitLimit", 4);
var queueLimit = builder.Configuration.GetValue("UploadRateLimit:QueueLimit", 128);
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permitLimit, "UploadRateLimit:PermitLimit");
ArgumentOutOfRangeException.ThrowIfNegative(queueLimit, "UploadRateLimit:QueueLimit");

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        var result = new UploadResult
        {
            Uploaded = false,
            Error = "上传服务繁忙，等待队列已满，请稍后重试"
        };
        await context.HttpContext.Response.WriteAsJsonAsync<object>(
            string.Equals(context.HttpContext.Request.RouteValues["action"]?.ToString(), "Upload", StringComparison.OrdinalIgnoreCase)
                ? new[] { result } : result, cancellationToken);
    };
    // 上传和转存共用处理名额，等待请求按先到先处理，避免无限积压
    options.AddConcurrencyLimiter("uploads", limiter =>
    {
        limiter.PermitLimit = permitLimit;
        limiter.QueueLimit = queueLimit;
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });
});
//注册Swagger生成器，定义一个或多个Swagger文件
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CnGal资料站 - 图床 API",
        Description = "我们欢迎开发者使用这些API开发各个平台应用，如有困难请咨询网站管理人员",
        Contact = new OpenApiContact
        {
            Name = "CnGal",
            Email = "help@cngal.org"
        },
        Version = "v1"
    });
    c.OperationFilter<SecurityRequirementsOperationFilter>();
    c.AddSecurityDefinition("oauth2", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "JWT授权(数据将在请求头中进行传输) 直接在下框中输入Bearer {token}（注意两者之间是一个空格）",
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey
    });
    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    c.IncludeXmlComments(xmlPath);
});
builder.Services.AddDrawingBedHttpClients();
//添加自定义服务
builder.Services.AddScoped<IQueryService, QueryService>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<IRecordService, RecordService>();
builder.Services.AddSingleton<IUploadService, UploadService>();
//注入HttpContext
builder.Services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
//依赖注入仓储
builder.Services.AddTransient(typeof(IRepository<,>), typeof(RepositoryBase<,>));
//添加OpenId 身份验证
//添加身份验证服务
builder.Services.AddAuthentication("Bearer")
    .AddJwtBearer("Bearer", options =>
    {
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateAudience = false
        };
    });
builder.Services.AddOptions<JwtBearerOptions>("Bearer")
    .Configure<IOptions<JwtAuthorityOptions>>((options, authority) =>
        options.Authority = authority.Value.Authority);

//添加授权范围
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ApiScope", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "FileAPI");
    });
});


//添加状态检查
builder.Services.AddHealthChecks();


var app = builder.Build();

// Configure the HTTP request pipeline.

app.UseSwagger(options =>
{
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
});
app.UseSwaggerUI();

app.UseCors(options =>
{
    options.AllowAnyOrigin()
          .AllowAnyMethod()
          .AllowAnyHeader();
});

//添加状态检查终结点
app.UseHealthChecks("/healthz", ServiceStatus.Options);

//添加身份验证中间件
app.UseAuthentication();

//添加账户中间件
app.UseAuthorization();
app.UseRateLimiter();


app.MapControllers().RequireAuthorization("ApiScope"); 

app.Run();
