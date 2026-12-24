using CnGalWebSite.Backend.Common.Authentication;
using CnGalWebSite.Backend.Common.EntityFramework;
using CnGalWebSite.Backend.Common.Swagger;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DrawingBed.Configuration;
using CnGalWebSite.DrawingBed.DataReositories;
using CnGalWebSite.DrawingBed.Infrastructure;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using CnGalWebSite.DrawingBed.Services;
using CnGalWebSite.HealthCheck.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using System.Reflection;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDrawingBedConfiguration();

// Add services to the container.

//添加数据库连接池
builder.Services.AddDbContextPool<AppDbContext>((provider, options) =>
{
    var connection = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Default;
    options.UseCnGalMySql(connection);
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
builder.Services.AddCnGalSwagger("CnGal资料站 - 图床 API", Assembly.GetExecutingAssembly());
builder.Services.AddDrawingBedHttpClients();
//添加自定义服务
builder.Services.AddSingleton<IAudioTranscoder, FfmpegAudioTranscoder>();
builder.Services.AddScoped<IQueryService, QueryService>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<IRecordService, RecordService>();
builder.Services.AddSingleton<IUploadService, UploadService>();
//注入HttpContext
builder.Services.AddHttpContextAccessor();
//依赖注入仓储
builder.Services.AddTransient(typeof(IRepository<,>), typeof(RepositoryBase<,>));
//添加OpenId 身份验证与授权范围
builder.Services.AddCnGalJwtBearer("FileAPI");
builder.Services.AddOptions<JwtBearerOptions>("Bearer")
    .Configure<IOptions<JwtAuthorityOptions>>((options, authority) =>
        options.Authority = authority.Value.Authority);


//添加状态检查
builder.Services.AddHealthChecks();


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
app.UseRateLimiter();


app.MapControllers().RequireAuthorization("ApiScope"); 

app.Run();
