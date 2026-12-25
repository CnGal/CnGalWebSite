using Blazored.LocalStorage;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.Kanban.Services;

/// <summary>浏览器存储不可用时，看板娘继续使用内存状态。</summary>
public sealed class KanbanStorage(ILocalStorageService storage, ILogger<KanbanStorage> logger)
{
    private readonly HashSet<string> unreadable = [];

    public async Task<T> GetItemAsync<T>(string key) where T : class
    {
        try
        {
            var value = await storage.GetItemAsync<T>(key);
            unreadable.Remove(key);
            return value;
        }
        catch (Exception ex)
        {
            // 各服务在加载后会立即保存。读取失败时禁止用默认值覆盖原数据。
            unreadable.Add(key);
            logger.LogWarning(ex, "无法读取看板娘设置 {Key}，本次使用内存状态", key);
            return null;
        }
    }

    public async Task SetItemAsync<T>(string key, T value)
    {
        if (unreadable.Contains(key)) return;
        try
        {
            await storage.SetItemAsync(key, value);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "无法保存看板娘设置 {Key}，本次使用内存状态", key);
        }
    }
}
