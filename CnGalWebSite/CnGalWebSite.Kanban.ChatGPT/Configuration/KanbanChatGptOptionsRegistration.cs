using CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService;
using Microsoft.Extensions.DependencyInjection;

namespace CnGalWebSite.Kanban.ChatGPT.Configuration;

public static class KanbanChatGptOptionsRegistration
{
    public static IServiceCollection AddKanbanChatGptConfiguration(this IServiceCollection services)
    {
        services.AddOptions<ChatGptOptions>()
            .BindConfiguration(ChatGptOptions.SectionName);

        services.AddOptions<CnGalApiOptions>()
            .BindConfiguration(CnGalApiOptions.SectionName);

        services.AddOptions<PersistentStorageOptions>()
            .BindConfiguration(PersistentStorageOptions.SectionName);

        services.AddHttpClient(KanbanHttpClients.Llm, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(55);
        });

        services.AddSingleton<IKanbanChatClientFactory, KanbanChatClientFactory>();

        return services;
    }
}
