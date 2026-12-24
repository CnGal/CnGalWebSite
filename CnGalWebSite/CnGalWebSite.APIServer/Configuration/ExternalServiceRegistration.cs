using CnGalWebSite.Core.Configuration;
using CnGalWebSite.Core.Services;
using Meilisearch;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CnGalWebSite.APIServer.Configuration;

public static class ExternalServiceRegistration
{
    public static IServiceCollection AddConfiguredMeilisearch(this IServiceCollection services)
    {
        return services.AddSingleton<MeilisearchClient>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<MeilisearchOptions>>()
                .GetOptional(MeilisearchOptions.SectionName);
            return new MeilisearchClient(settings.BaseAddress, settings.ApiKey);
        });
    }

    public static IServiceCollection AddConfiguredMailKit(this IServiceCollection services)
    {
        return services.AddScoped<IEmailSender, SmtpEmailSender>();
    }
}
