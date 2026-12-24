using CnGalWebSite.Kanban.ChatGPT.Services.Storage;
using CnGalWebSite.Kanban.ChatGPT.Services.UserProfileService;
using Microsoft.Extensions.DependencyInjection;

namespace CnGalWebSite.Kanban.ChatGPT.Extensions
{
    /// <summary>
    /// 服务集合扩展方法
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 添加用户个性化服务（与调用方 KanbanService / UserAnalysisService 一致保持 Singleton 生命周期）
        /// </summary>
        public static IServiceCollection AddUserProfileServices(this IServiceCollection services)
        {
            services.AddSingleton<IPersistentStorage, JsonFileStorage>();
            services.AddSingleton<IUserProfileService, UserProfileService>();
            services.AddSingleton<ISelfMemoryService, SelfMemoryService>();

            return services;
        }
    }
}
