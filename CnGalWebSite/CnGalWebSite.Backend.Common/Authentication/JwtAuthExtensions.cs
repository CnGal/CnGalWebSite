using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System;

namespace CnGalWebSite.Backend.Common.Authentication
{
    public static class JwtAuthExtensions
    {
        public static IServiceCollection AddCnGalJwtBearer(
            this IServiceCollection services,
            string requiredScope,
            string? authority = null,
            Action<JwtBearerOptions>? configureJwt = null)
        {
            services.AddAuthentication("Bearer")
                .AddJwtBearer("Bearer", options =>
                {
                    if (!string.IsNullOrWhiteSpace(authority))
                    {
                        options.Authority = authority;
                    }

                    options.RequireHttpsMetadata = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateAudience = false
                    };
                    configureJwt?.Invoke(options);
                });

            services.AddAuthorization(options =>
            {
                options.AddPolicy("ApiScope", policy =>
                {
                    policy.RequireAuthenticatedUser();
                    policy.RequireClaim("scope", requiredScope);
                });
            });

            return services;
        }
    }
}
