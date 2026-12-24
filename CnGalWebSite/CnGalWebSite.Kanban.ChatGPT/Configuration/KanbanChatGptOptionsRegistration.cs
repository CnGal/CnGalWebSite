using Microsoft.Extensions.Options;
using System.Net.Http.Headers;

namespace CnGalWebSite.Kanban.ChatGPT.Configuration;

public static class KanbanChatGptOptionsRegistration
{
    public static IServiceCollection AddKanbanChatGptConfiguration(this IServiceCollection services)
    {
        services.AddOptions<ChatGptOptions>()
            .BindConfiguration(ChatGptOptions.SectionName);

        // 只有模型专用客户端携带凭据，站内 API 继续使用无凭据的默认客户端。
        services.AddHttpClient(ChatGptOptions.SectionName, (provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<ChatGptOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseAddress.TrimEnd('/') + "/");
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        });

        services.AddOptions<CnGalApiOptions>()
            .BindConfiguration(CnGalApiOptions.SectionName);

        services.AddOptions<PersistentStorageOptions>()
            .BindConfiguration(PersistentStorageOptions.SectionName);

        return services;
    }
}
