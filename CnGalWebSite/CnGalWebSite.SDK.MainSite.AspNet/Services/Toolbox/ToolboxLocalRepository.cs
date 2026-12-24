using System.Text.Json;
using CnGalWebSite.SDK.MainSite.Services.Toolbox;
using Microsoft.JSInterop;

namespace CnGalWebSite.SDK.MainSite.AspNet.Services.Toolbox;

public sealed class ToolboxLocalRepository<TEntity>(IJSRuntime jsRuntime) : IToolboxLocalRepository<TEntity>
    where TEntity : class
{
    private readonly string _storageKey = $"main-site-toolbox:{typeof(TEntity).Name.ToLowerInvariant()}";
    private readonly SemaphoreSlim _storageLock = new(1, 1);
    private List<TEntity>? _items;

    public async Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _storageLock.WaitAsync(cancellationToken);
        try
        {
            return await LoadAsync(cancellationToken);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    public async Task<TEntity> InsertAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        await SaveAsync(items => items.Add(entity), cancellationToken);
        return entity;
    }

    public Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default)
        => SaveAsync(items => items.Remove(entity), cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken = default)
        => SaveAsync(null, cancellationToken);

    private async Task SaveAsync(Action<List<TEntity>>? change, CancellationToken cancellationToken)
    {
        await _storageLock.WaitAsync(cancellationToken);
        try
        {
            // 写入成功后再替换缓存，防止失败的增删被下一次保存意外提交。
            var current = await LoadAsync(cancellationToken);
            var next = change is null ? current : new List<TEntity>(current);
            change?.Invoke(next);
            await jsRuntime.InvokeVoidAsync("localStorage.setItem", cancellationToken, _storageKey, JsonSerializer.Serialize(next));
            _items = next;
        }
        catch (Exception ex) when (IsStorageFailure(ex, cancellationToken))
        {
            throw new ToolboxStorageException("无法保存工具箱数据，请检查浏览器存储权限或可用空间。", ex);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    private async Task<List<TEntity>> LoadAsync(CancellationToken cancellationToken)
    {
        if (_items is not null) return _items;

        try
        {
            var json = await jsRuntime.InvokeAsync<string?>("localStorage.getItem", cancellationToken, _storageKey);
            return _items = string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<TEntity>>(json) ?? [];
        }
        catch (Exception ex) when (IsStorageFailure(ex, cancellationToken))
        {
            throw new ToolboxStorageException("无法读取工具箱数据，请检查浏览器存储权限。", ex);
        }
        catch (JsonException ex)
        {
            throw new ToolboxStorageException("本地工具箱数据格式异常，已保留原始记录。", ex);
        }
    }

    private static bool IsStorageFailure(Exception ex, CancellationToken cancellationToken)
        => ex is JSDisconnectedException or JSException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);
}
