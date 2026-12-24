using CnGalWebSite.HealthCheck.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;

namespace CnGalWebSite.HealthCheck.Extensions
{
    /// <summary>
    /// 面向所有 Web / SSR / API 服务的轻量公共宿主扩展（仅依赖 Microsoft.AspNetCore.App，零第三方重型包）。
    /// </summary>
    public static class WebHostDefaultsExtensions
    {
        public static IServiceCollection AddCnGalProxyHeaders(this IServiceCollection services)
        {
            return services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            });
        }

        public static IApplicationBuilder UseCnGalProxyHeaders(this IApplicationBuilder app, bool forceHttps = false)
        {
            if (forceHttps)
            {
                app.Use((context, next) =>
                {
                    context.Request.Scheme = "https";
                    return next();
                });
            }

            return app.UseForwardedHeaders();
        }

        public static IApplicationBuilder UseCnGalHealthChecks(this IApplicationBuilder app, bool useJsonResponse = true)
        {
            return useJsonResponse
                ? app.UseHealthChecks("/healthz", ServiceStatus.Options)
                : app.UseHealthChecks("/healthz", new HealthCheckOptions());
        }

        public static IApplicationBuilder UseCnGalCors(this IApplicationBuilder app)
        {
            return app.UseCors(options =>
            {
                options.AllowAnyOrigin()
                    .AllowAnyMethod()
                    .AllowAnyHeader();
            });
        }
    }
}
