using System.Text.Json;
using Blazored.LocalStorage;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

/// <summary>Draft state and serialized operations for a single domain editing session.</summary>
public sealed class EditDraftController<TDraft>(string key, ILocalStorageService storage,
    ICgToastService toast, Func<TDraft?> getData, Action<TDraft> setData) : IAsyncDisposable
    where TDraft : class
{
    private readonly EditDraftStore _store = new(storage);
    private readonly DraftSaveLoop _saveLoop = new();
    private readonly CancellationTokenSource _lifetime = new();
    private Task _initialization = Task.CompletedTask, _loading = Task.CompletedTask,
        _submission = Task.CompletedTask, _discard = Task.CompletedTask, _leaving = Task.CompletedTask;
    private Task? _disposal;
    private string? _lastSavedSnapshot;
    private bool _initialized, _disposed, _submitPending, _submitted, _readable = true;

    public string Key { get; set; } = key;
    internal Func<EditDraftStore, string, CancellationToken, Task<bool>>? RestoreSections { get; set; }
    internal Func<SectionDraft?>? CaptureSections { get; set; }
    internal Func<TDraft>? ResetSections { get; set; }
    internal Func<CancellationToken, Task>? SaveRelated { get; set; }
    internal Func<bool>? HasUnsavedRelated { get; set; }
    internal Func<Task>? ClearRelated { get; set; }
    internal void PreserveStoredDraft() => _readable = false;

    private ValueTask PersistSectionsAsync(SectionDraft? data, CancellationToken token) =>
        data == null ? _store.RemoveAsync(Key, token) : _store.WriteAsync(Key, data, token);

    internal async Task SaveSectionsNowAsync()
    {
        Token.ThrowIfCancellationRequested();
        // 刷新和提交前保留内存输入。浏览器存储异常不阻断在线操作，也不能覆盖未读出的原稿。
        var data = CaptureSections?.Invoke();
        if (!_readable) return;
        try
        {
            if (CaptureSections != null) await PersistSectionsAsync(data, Token);
            else if (SaveRelated != null && getData() is { } current) await _store.WriteAsync(Key, current, Token);
            if (SaveRelated != null) await SaveRelated(Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            toast.Show("草稿保存失败，请勿关闭页面", ex.Message, "warning");
        }
        Token.ThrowIfCancellationRequested();
    }

    internal Task ExclusiveAsync(Func<Task> action) => SubmitAsync(action);

    public event Action? Changed;
    public Func<Task> FlushInputs { get; set; } = () => Task.CompletedTask;
    public Func<Func<Task>, Task> Dispatch { get; set; } = work => work();
    public CancellationToken Token => _lifetime.Token;
    public bool IsDisposed => _disposed;
    public bool IsLoading { get; private set; } = true;
    public bool IsSubmitting { get; private set; }
    public bool HasDraftRecovered { get; private set; }
    public TDraft? OriginalData { get; private set; }

    public Task InitializeAsync(Func<Task> load)
    {
        if (_initialized || _disposed) return _initialization;
        _initialized = true;
        return _initialization = InitializeCoreAsync(load);
    }

    private async Task InitializeCoreAsync(Func<Task> load)
    {
        await LoadAsync(load);
        if (_disposed) return;
        _lastSavedSnapshot = Snapshot(getData());
        _saveLoop.Start(token => Dispatch(() => SaveCoreAsync(token)));
    }

    public Task LoadAsync(Func<Task> load) => _disposed ? Task.CompletedTask
        : !_loading.IsCompleted ? _loading : _loading = LoadCoreAsync(load);

    private async Task LoadCoreAsync(Func<Task> load)
    {
        IsLoading = true;
        NotifyChanged();
        try { await load(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        finally { IsLoading = false; NotifyChanged(); }
    }

    public async Task<TDraft> RestoreAsync(TDraft original)
    {
        OriginalData = Clone(original);
        HasDraftRecovered = false;
        _readable = true;
        var data = original;
        try
        {
            if (RestoreSections != null)
                HasDraftRecovered = await RestoreSections(_store, Key, Token);
            else
            {
                var draft = await _store.ReadAsync<TDraft>(Key, Token);
                Token.ThrowIfCancellationRequested();
                if (draft is not null) { data = draft; HasDraftRecovered = true; }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _readable = false;
            HasDraftRecovered = true;
            toast.Show("草稿读取失败，已暂停自动保存", ex.Message, "warning");
        }
        _lastSavedSnapshot = Snapshot(data);
        return data;
    }

    public Task DiscardAsync() => _disposed ? Task.CompletedTask
        : !_discard.IsCompleted ? _discard : _discard = DiscardCoreAsync();

    private async Task DiscardCoreAsync()
    {
        using var lease = await _saveLoop.EnterAsync(Token);
        if (OriginalData is null || getData() is null || _disposed || _submitted) return;
        try
        {
            if (ClearRelated != null) await ClearRelated();
            await _store.RemoveAsync(Key, Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            toast.Show("删除草稿失败", ex.Message, "warning");
            return;
        }
        var data = ResetSections?.Invoke() ?? Clone(OriginalData);
        setData(data);
        HasDraftRecovered = false;
        _lastSavedSnapshot = Snapshot(data);
        _readable = true;
        NotifyChanged();
    }

    public Task SubmitAsync(Func<Task> submit) => _submitPending || _submitted || _disposed
        ? _submission : _submission = SubmitCoreAsync(submit);

    private async Task SubmitCoreAsync(Func<Task> submit)
    {
        _submitPending = true;
        try
        {
            using var lease = await _saveLoop.EnterAsync(Token);
            await FlushInputs();
            Token.ThrowIfCancellationRequested();
            IsSubmitting = true;
            NotifyChanged();
            await submit();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception ex) { toast.Show("操作未完成，请保留当前页面", ex.Message, "error"); }
        finally { _submitPending = false; IsSubmitting = false; NotifyChanged(); }
    }

    /// <summary>Called by the domain submit operation while it owns the shared gate.</summary>
    public async Task CompleteAsync()
    {
        _submitted = true;
        if (!_readable) return;
        try
        {
            if (ClearRelated != null) await ClearRelated();
            await _store.RemoveAsync(Key, Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            toast.Show("已提交，但未能清理本机草稿", ex.Message, "warning");
        }
    }

    internal async Task SaveNowAsync()
    {
        using var lease = await _saveLoop.EnterAsync(Token);
        await SaveCoreAsync(Token);
        NotifyChanged();
    }

    public Task SaveAndLeaveAsync(Action navigate) => _disposed ? Task.CompletedTask
        : !_leaving.IsCompleted ? _leaving : _leaving = SaveAndLeaveCoreAsync(navigate);

    private async Task SaveAndLeaveCoreAsync(Action navigate)
    {
        using var lease = await _saveLoop.EnterAsync(Token);
        if (!await SaveCoreAsync(Token)) return;
        if (!_disposed && !Token.IsCancellationRequested) navigate();
    }

    private async Task<bool> SaveCoreAsync(CancellationToken token)
    {
        if (_disposed || _submitted || getData() is null || IsLoading || IsSubmitting) return true;
        try
        {
            await FlushInputs();
            token.ThrowIfCancellationRequested();
            Token.ThrowIfCancellationRequested();
            if (_readable && SaveRelated != null) await SaveRelated(token);
            var data = getData();
            var snapshot = Snapshot(data);
            if (data is null || (snapshot == _lastSavedSnapshot && (_readable || HasUnsavedRelated?.Invoke() != true))) return true;
            if (!_readable)
            {
                toast.Show("草稿不可读，未保存新的输入", "请先复制需要保留的内容。", "warning");
                return false;
            }
            if (CaptureSections != null) await PersistSectionsAsync(CaptureSections(), token);
            else await _store.WriteAsync(Key, data, token);
            _lastSavedSnapshot = snapshot;
            if (CaptureSections != null) NotifyChanged();
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || _lifetime.IsCancellationRequested) { }
        catch (Exception ex) { toast.Show("草稿保存失败，请勿关闭页面", ex.Message, "warning"); }
        return false;
    }

    private static string? Snapshot(TDraft? data) => data is null ? null : JsonSerializer.Serialize(data);
    private static TDraft Clone(TDraft data) => JsonSerializer.Deserialize<TDraft>(JsonSerializer.Serialize(data))!;
    internal void NotifyChanged() { if (!_disposed) Changed?.Invoke(); }

    public ValueTask DisposeAsync() => new(_disposal ??= DisposeCoreAsync());

    private async Task DisposeCoreAsync()
    {
        // 路由切换时组件可能已从 DOM 移除。保存已同步到模型的输入，避免向新页面刷新旧编辑器。
        var saveLast = _initialized && !IsLoading && !_submitted && _readable && (CaptureSections != null || SaveRelated != null);
        _disposed = true;
        await _lifetime.CancelAsync();
        try
        {
            await Task.WhenAll(_saveLoop.DisposeAsync().AsTask(), _initialization, _loading,
                _submission, _discard, _leaving);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        finally
        {
            try
            {
                if (saveLast && !_submitted && getData() is { } data)
                {
                    if (SaveRelated != null) await SaveRelated(CancellationToken.None);
                    if (Snapshot(data) != _lastSavedSnapshot)
                    {
                        if (CaptureSections != null) await PersistSectionsAsync(CaptureSections(), CancellationToken.None);
                        else await _store.WriteAsync(Key, data, CancellationToken.None);
                    }
                }
            }
            catch (Exception ex) { toast.Show("离页时未能保存本机草稿", ex.Message, "warning"); }
            _lifetime.Dispose();
        }
    }
}
