using CnGalWebSite.Kanban.ChatGPT.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.Storage
{
    /// <summary>
    /// 零依赖原子 JSON 文件持久化存储实现：
    /// 使用临时文件 + File.Move 原子替换避免崩溃损坏、以相对文件名存储元数据、
    /// 异步按需初始化并通过 PeriodicTimer 优雅清理过期数据。
    /// </summary>
    public sealed class JsonFileStorage : IPersistentStorage, IAsyncDisposable, IDisposable
    {
        private readonly ILogger<JsonFileStorage> _logger;
        private readonly string _storageDirectory;
        private readonly JsonSerializerOptions _jsonOptions;
        private readonly ConcurrentDictionary<string, StorageMetadata> _metadata = new();
        private readonly SemaphoreSlim _fileLock = new(1, 1);
        private readonly CancellationTokenSource _cleanupCts = new();
        private readonly Task _cleanupLoopTask;
        private bool _initialized;
        private int _disposed;

        private sealed class StorageMetadata
        {
            public DateTime CreatedAt { get; set; }
            public DateTime? ExpiresAt { get; set; }
            public string? FileName { get; set; }
            // 兼容旧版 _metadata.json 中的绝对路径字段
            public string FilePath { get; set; } = "";
        }

        public JsonFileStorage(
            IOptions<PersistentStorageOptions> persistentStorageOptions,
            ILogger<JsonFileStorage> logger,
            TimeSpan? cleanupInterval = null)
        {
            _logger = logger;
            _storageDirectory = persistentStorageOptions.Value.Directory;
            Directory.CreateDirectory(_storageDirectory);

            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            var interval = cleanupInterval ?? TimeSpan.FromHours(1);
            _cleanupLoopTask = RunCleanupLoopAsync(interval, _cleanupCts.Token);

            _logger.LogInformation("JSON文件存储已初始化，存储目录：{Directory}", _storageDirectory);
        }

        public async Task SaveAsync<T>(string key, T data, TimeSpan? expiration = null)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Key不能为空", nameof(key));
            }

            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            await _fileLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await EnsureInitializedLockedAsync().ConfigureAwait(false);

                var fileName = $"{GetSafeFileName(key)}.json";
                var filePath = Path.Combine(_storageDirectory, fileName);

                var json = JsonSerializer.Serialize(data, _jsonOptions);
                await WriteFileAtomicAsync(filePath, json).ConfigureAwait(false);

                var now = DateTime.UtcNow;
                var metadata = new StorageMetadata
                {
                    CreatedAt = now,
                    ExpiresAt = expiration.HasValue ? now.Add(expiration.Value) : null,
                    FileName = fileName,
                    FilePath = fileName,
                };

                _metadata.AddOrUpdate(key, metadata, (_, _) => metadata);
                await SaveMetadataLockedAsync().ConfigureAwait(false);

                _logger.LogDebug("数据已保存，键：{Key}，文件：{FileName}", key, fileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "保存数据失败，键：{Key}", key);
                throw;
            }
            finally
            {
                _fileLock.Release();
            }
        }

        public async Task<T?> LoadAsync<T>(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return default;
            }

            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            await _fileLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await EnsureInitializedLockedAsync().ConfigureAwait(false);

                if (!_metadata.TryGetValue(key, out var metadata))
                {
                    return default;
                }

                if (IsExpired(metadata))
                {
                    await DeleteInternalLockedAsync(key).ConfigureAwait(false);
                    return default;
                }

                var filePath = ResolveFilePath(metadata);
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    _metadata.TryRemove(key, out _);
                    await SaveMetadataLockedAsync().ConfigureAwait(false);
                    return default;
                }

                var json = await File.ReadAllTextAsync(filePath).ConfigureAwait(false);
                var result = JsonSerializer.Deserialize<T>(json, _jsonOptions);

                _logger.LogDebug("数据已加载，键：{Key}", key);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载数据失败，键：{Key}", key);
                return default;
            }
            finally
            {
                _fileLock.Release();
            }
        }

        public async Task DeleteAsync(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            await _fileLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await EnsureInitializedLockedAsync().ConfigureAwait(false);
                await DeleteInternalLockedAsync(key).ConfigureAwait(false);
            }
            finally
            {
                _fileLock.Release();
            }
        }

        public async Task<bool> ExistsAsync(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            await _fileLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await EnsureInitializedLockedAsync().ConfigureAwait(false);

                if (!_metadata.TryGetValue(key, out var metadata))
                {
                    return false;
                }

                if (IsExpired(metadata))
                {
                    await DeleteInternalLockedAsync(key).ConfigureAwait(false);
                    return false;
                }

                var filePath = ResolveFilePath(metadata);
                return !string.IsNullOrEmpty(filePath) && File.Exists(filePath);
            }
            finally
            {
                _fileLock.Release();
            }
        }

        public async Task<IReadOnlyList<string>> ListKeysAsync(string? prefix = null, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            await _fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await EnsureInitializedLockedAsync().ConfigureAwait(false);

                var expired = new List<string>();
                var keys = new List<string>();
                foreach (var kvp in _metadata)
                {
                    if (IsExpired(kvp.Value))
                    {
                        expired.Add(kvp.Key);
                        continue;
                    }

                    if (string.IsNullOrEmpty(prefix) || kvp.Key.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        keys.Add(kvp.Key);
                    }
                }

                foreach (var key in expired)
                {
                    await DeleteInternalLockedAsync(key).ConfigureAwait(false);
                }

                return keys;
            }
            finally
            {
                _fileLock.Release();
            }
        }

        public async Task CleanupExpiredAsync()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            await _fileLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await EnsureInitializedLockedAsync().ConfigureAwait(false);

                var expiredKeys = new List<string>();
                foreach (var kvp in _metadata)
                {
                    if (IsExpired(kvp.Value))
                    {
                        expiredKeys.Add(kvp.Key);
                    }
                }

                foreach (var key in expiredKeys)
                {
                    await DeleteInternalLockedAsync(key).ConfigureAwait(false);
                }

                if (expiredKeys.Count > 0)
                {
                    _logger.LogInformation("清理了 {Count} 个过期数据", expiredKeys.Count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "清理过期数据失败");
            }
            finally
            {
                _fileLock.Release();
            }
        }

        private async Task RunCleanupLoopAsync(TimeSpan interval, CancellationToken cancellationToken)
        {
            try
            {
                using var timer = new PeriodicTimer(interval);
                while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    await CleanupExpiredAsync().ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "定时清理存储循环异常");
            }
        }

        private async Task EnsureInitializedLockedAsync()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            var metadataPath = Path.Combine(_storageDirectory, "_metadata.json");
            if (!File.Exists(metadataPath))
            {
                return;
            }

            try
            {
                var json = await File.ReadAllTextAsync(metadataPath).ConfigureAwait(false);
                var metadata = JsonSerializer.Deserialize<Dictionary<string, StorageMetadata>>(json, _jsonOptions);
                if (metadata != null)
                {
                    foreach (var kvp in metadata)
                    {
                        _metadata.TryAdd(kvp.Key, kvp.Value);
                    }
                }

                _logger.LogDebug("加载了 {Count} 条元数据", _metadata.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载元数据失败");
            }
        }

        private async Task DeleteInternalLockedAsync(string key)
        {
            if (!_metadata.TryRemove(key, out var metadata))
            {
                return;
            }

            try
            {
                var filePath = ResolveFilePath(metadata);
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    File.Delete(filePath);
                }

                await SaveMetadataLockedAsync().ConfigureAwait(false);
                _logger.LogDebug("数据已删除，键：{Key}", key);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "删除数据失败，键：{Key}", key);
            }
        }

        private async Task SaveMetadataLockedAsync()
        {
            var metadataPath = Path.Combine(_storageDirectory, "_metadata.json");
            try
            {
                var snapshot = _metadata.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
                var json = JsonSerializer.Serialize(snapshot, _jsonOptions);
                await WriteFileAtomicAsync(metadataPath, json).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "保存元数据失败");
            }
        }

        private async Task WriteFileAtomicAsync(string targetPath, string content)
        {
            var tempPath = Path.Combine(_storageDirectory, $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllTextAsync(tempPath, content).ConfigureAwait(false);
                File.Move(tempPath, targetPath, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // 忽略临时文件清理失败
                }

                throw;
            }
        }

        private string ResolveFilePath(StorageMetadata metadata)
        {
            if (!string.IsNullOrWhiteSpace(metadata.FileName))
            {
                return Path.Combine(_storageDirectory, Path.GetFileName(metadata.FileName));
            }

            if (string.IsNullOrWhiteSpace(metadata.FilePath))
            {
                return string.Empty;
            }

            // 兼容旧版绝对路径：优先定位到当前存储目录下的同名文件
            var fileName = Path.GetFileName(metadata.FilePath);
            var localCandidate = Path.Combine(_storageDirectory, fileName);
            if (File.Exists(localCandidate))
            {
                return localCandidate;
            }

            return File.Exists(metadata.FilePath) ? metadata.FilePath : localCandidate;
        }

        private static bool IsExpired(StorageMetadata metadata)
        {
            if (!metadata.ExpiresAt.HasValue)
            {
                return false;
            }

            var expiresUtc = metadata.ExpiresAt.Value.Kind == DateTimeKind.Utc
                ? metadata.ExpiresAt.Value
                : metadata.ExpiresAt.Value.ToUniversalTime();
            return DateTime.UtcNow > expiresUtc;
        }

        private static string GetSafeFileName(string key)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var safeKey = key;
            foreach (var invalidChar in invalidChars)
            {
                safeKey = safeKey.Replace(invalidChar, '_');
            }

            if (safeKey.Length > 200)
            {
                safeKey = safeKey[..200];
            }

            return safeKey;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _cleanupCts.Cancel();
            try
            {
                await _cleanupLoopTask.ConfigureAwait(false);
            }
            catch
            {
                // 忽略退出期间的取消异常
            }

            _cleanupCts.Dispose();
            _fileLock.Dispose();
        }

        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
