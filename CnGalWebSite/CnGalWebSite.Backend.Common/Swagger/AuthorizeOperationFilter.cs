using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Linq;

namespace CnGalWebSite.Backend.Common.Swagger
{
    /// <summary>
    /// 轻量自研 Swagger 授权操作过滤器，替代第三方 Swashbuckle.AspNetCore.Filters 的单行 SecurityRequirementsOperationFilter 依赖。
    /// </summary>
    public sealed class AuthorizeOperationFilter : IOperationFilter
    {
        private readonly string _schemeName;

        public AuthorizeOperationFilter(string schemeName = "oauth2")
        {
            _schemeName = schemeName;
        }

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
            if (metadata.OfType<IAllowAnonymous>().Any())
            {
                return;
            }

            if (!metadata.OfType<IAuthorizeData>().Any())
            {
                return;
            }

            operation.Responses?.TryAdd("401", new OpenApiResponse { Description = "Unauthorized" });
            operation.Responses?.TryAdd("403", new OpenApiResponse { Description = "Forbidden" });

            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(_schemeName, context.Document)] = []
            });
        }
    }
}
