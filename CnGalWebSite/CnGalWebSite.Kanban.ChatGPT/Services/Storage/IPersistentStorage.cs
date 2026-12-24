using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.Storage
{
    /// <summary>
    /// 持久化存储接口
    /// </summary>
    public interface IPersistentStorage
    {
        /// <summary>
        /// 保存数据
        /// </summary>
        Task SaveAsync<T>(string key, T data, TimeSpan? expiration = null);

        /// <summary>
        /// 读取数据
        /// </summary>
        Task<T?> LoadAsync<T>(string key);

        /// <summary>
        /// 删除数据
        /// </summary>
        Task DeleteAsync(string key);

        /// <summary>
        /// 检查数据是否存在
        /// </summary>
        Task<bool> ExistsAsync(string key);

        /// <summary>
        /// 枚举未过期的键（可按前缀过滤）
        /// </summary>
        Task<IReadOnlyList<string>> ListKeysAsync(string? prefix = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// 清理过期数据
        /// </summary>
        Task CleanupExpiredAsync();
    }
}
