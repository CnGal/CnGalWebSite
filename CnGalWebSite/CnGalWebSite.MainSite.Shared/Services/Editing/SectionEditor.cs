using System.Text.Json;
using System.Reflection;
using System.ComponentModel.DataAnnotations;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.SDK.MainSite.Models;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

public interface IEditSections
{
    EditLayout Layout { get; }
    EditRecovery? Recovery { get; }
    IReadOnlyList<string> Warnings { get; }
    bool Locked(Operation op);
    bool Preview(Operation op);
    bool Recovered(Operation op);
    bool Conflict(Operation op);
    string? Note { get; set; }
    Operation? InvalidPart { get; }
    string InputComparison(Operation op);
    Task KeepInputAsync(Operation op);
    bool CanSubmit { get; }
    bool Busy { get; }
    bool HasLocal { get; }
    bool HasLegacy { get; }
    Task ReadLegacyAsync();
    string? Feedback { get; }
    string? LocalComparison(Operation op);
    string CurrentComparison(Operation op);
    Task RefreshAsync();
    Task ContinueAsync();
    Task UseCurrentAsync(Operation op);
}

public sealed class SectionDraft
{
    public string? Owner { get; set; }
    public EditMode? Mode { get; set; }
    public string? GroupRevision { get; set; }
    public string? Note { get; set; }
    public Dictionary<Operation, string> Revisions { get; set; } = [];
    public EditParts Parts { get; set; } = new();
}

/// <summary>The server baseline, visible values and local inputs have independent lifetimes.</summary>
public sealed class SectionEditor<T>(EditLayout layout, EditFormResponse<T> form, string owner,
    EditDraftController<T> draft, ICgToastService toast,
    Func<bool, Task<EditFormResponse<T>>> load, Func<T, EditSubmission, Task<SdkResult<long>>> send)
    : IEditSections where T : BaseEditModel
{
    private readonly Dictionary<Operation, EditSectionState> _states = form.Sections.ToDictionary(s => s.Operation);
    private readonly HashSet<Operation> _recovered = [];
    private readonly HashSet<Operation> _changed = [];
    private readonly HashSet<Operation> _confirmed = [];
    private readonly HashSet<Operation> _recheck = [];
    private readonly Dictionary<Operation, EditSectionState> _conflicts = [];
    private SectionDraft _local = new() { Owner = owner, Mode = form.Mode, GroupRevision = form.GroupRevision };
    private string? _legacyKey;
    private EditDraftStore? _legacyStore;
    private T? _legacy;
    public bool HasLegacy => _legacyKey != null;
    private T _initial = default!;
    private T _working = default!;
    private bool _pendingReview;

    public EditLayout Layout => layout;
    public EditRecovery? Recovery => form.Recovery;
    public IReadOnlyList<string> Warnings => form.Warnings;
    public bool Locked(Operation op) => _states[op].State == EditState.Locked;
    public bool Preview(Operation op) => (_conflicts.GetValueOrDefault(op) ?? _states[op]).State == EditState.Preview;
    public bool Recovered(Operation op) => _recovered.Contains(op);
    public bool Conflict(Operation op) => _conflicts.ContainsKey(op);
    public bool CanSubmit => _states.Keys.Any(op => !Locked(op) && !Conflict(op)) &&
        (form.Mode != EditMode.ResumeCreation || !Locked(layout.Main) && _conflicts.Count == 0);
    public string? Note { get => _working.Note; set => _working.Note = value; }
    public Operation? InvalidPart { get; private set; }
    public bool Busy => draft.IsSubmitting || draft.IsDisposed;
    public bool HasLocal => _local.Revisions.Count > 0 || !string.IsNullOrEmpty(_local.Note);
    public string? Feedback { get; private set; }
    private static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static T Clone(T data) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(data))!;
    private static BaseEditModel Copy(BaseEditModel value) =>
        (BaseEditModel)JsonSerializer.Deserialize(JsonSerializer.Serialize(value, value.GetType()), value.GetType())!;
    private static string Text(BaseEditModel value) => JsonSerializer.Serialize(value, value.GetType(), Readable);
    private string Describe(Operation op, BaseEditModel data)
    {
        var lines = new List<string>();
        foreach (var field in data.GetType().GetProperties())
        {
            if (!field.CanRead || field.Name is "Note" or "Id" ||
                op != layout.Main && field.Name is "Name" or "Type") continue;
            var label = field.GetCustomAttribute<DisplayAttribute>()?.Name ?? field.Name;
            var value = field.GetValue(data);
            if (field.Name == "Context") return value?.ToString() ?? "（空）";
            var content = value switch
            {
                null or "" => "（空）",
                string text => text,
                ValueType scalar => scalar.ToString(),
                _ => JsonSerializer.Serialize(value, Readable)
            };
            lines.Add($"{label}　{content}");
        }
        return string.Join("\n", lines);
    }
    public string CurrentComparison(Operation op) => Describe(op, layout[op].Get(form.Data));
    public string InputComparison(Operation op) => Describe(op, layout[op].Get(_working));
    public string? LocalComparison(Operation op)
    {
        var value = layout[op].Read(_local.Parts) ?? (_legacy == null ? null : layout[op].Get(_legacy));
        return value != null && value.Id == form.Data.Id ? Describe(op, value) : null;
    }

    public Task ReadLegacyAsync() => draft.ExclusiveAsync(async () =>
    {
        if (_legacyStore == null || _legacyKey == null || form.Recovery != null) return;
        var old = await _legacyStore.ReadAsync<T>(_legacyKey, draft.Token);
        draft.Token.ThrowIfCancellationRequested();
        if (old?.Id != form.Data.Id) throw new InvalidDataException("旧草稿与当前对象不符。");
        _legacy = old;
        _legacyKey = null;
        Feedback = "旧草稿没有账号和版本信息，仅供展开对照。需要的内容可手动复制到可编辑分区。";
    });

    private void SyncEntryType()
    {
        if (_working is not EstablishEntryViewModel entry) return;
        entry.Type = entry.Main.Type;
        if (!Locked(Operation.EstablishAddInfor)) entry.AddInfor.Type = entry.Type;
        if (!Locked(Operation.EstablishRelevances)) entry.Relevances.Type = entry.Type;
    }

    public Task<T> InitializeAsync()
    {
        _working = Clone(form.Data);
        foreach (var part in layout.Sections) ApplyInitial(part, form);
        SyncEntryType();
        _initial = Clone(_working);
        draft.RestoreSections = RestoreAsync;
        draft.SaveSections = SaveAsync;
        draft.ResetSections = Reset;
        return draft.RestoreAsync(_working);
    }

    private void ApplyInitial(EditSection part, EditFormResponse<T> response)
    {
        var op = part.Operation;
        var recovered = response.Recovery == null || Locked(op) ? null : part.Read(response.Recovery.Parts);
        if (recovered != null) _recovered.Add(op);
        else _recovered.Remove(op);
        part.Set(_working, Copy(recovered ?? part.Get(response.Data)));
        if (op == layout.Main && _working is EstablishEntryViewModel entry) entry.Type = entry.Main.Type;
    }

    private T Reset()
    {
        _local = new() { Owner = owner, Mode = form.Mode, GroupRevision = form.GroupRevision };
        _changed.Clear();
        _legacy = null;
        foreach (var state in _conflicts.Values) _states[state.Operation] = state;
        _conflicts.Clear();
        _working = Clone(_initial);
        _recovered.Clear();
        foreach (var part in layout.Sections)
            if (form.Recovery != null && !Locked(part.Operation) && part.Read(form.Recovery.Parts) != null)
                _recovered.Add(part.Operation);
        SyncEntryType();
        return _working;
    }

    private async Task<bool> RestoreAsync(EditDraftStore store, string key, CancellationToken token)
    {
        var saved = await store.ReadAsync<SectionDraft>(key, token);
        token.ThrowIfCancellationRequested();
        if (saved == null)
        {
            var suffix = "_" + owner;
            if (form.Recovery == null && form.Mode == EditMode.Existing && owner.Length > 0 &&
                key.EndsWith(suffix, StringComparison.Ordinal) && await store.ExistsAsync(key[..^suffix.Length], token))
            {
                _legacyKey = key[..^suffix.Length];
                _legacyStore = store;
            }
            return false;
        }
        if (saved.Owner != owner || saved.Parts == null || saved.Revisions == null) throw new InvalidDataException("草稿身份或格式不匹配");
        if (saved.Revisions.Keys.Any(op => !_states.ContainsKey(op) || layout[op].Read(saved.Parts)?.Id != form.Data.Id))
            throw new InvalidDataException("草稿分区与当前对象不匹配");
        _local = saved;
        if (saved.Mode != null && (saved.Mode != form.Mode || saved.GroupRevision != form.GroupRevision))
            Feedback = "草稿对应的创建组已变化，旧内容仅供对照。";
        return form.Recovery == null && MergeDraft();
    }

    private bool MergeDraft()
    {
        if (_local.Mode != null && (_local.Mode != form.Mode || _local.GroupRevision != form.GroupRevision)) return false;
        // 只填写提交说明时没有分区版本。若草稿包含分区，仍需至少一个版本匹配才能带入说明。
        var merged = _local.Revisions.Count == 0 && !string.IsNullOrEmpty(_local.Note);
        foreach (var part in layout.Sections)
        {
            var op = part.Operation;
            if (Locked(op) || Conflict(op) || _local.Revisions.GetValueOrDefault(op) != _states[op].Revision ||
                part.Read(_local.Parts) is not { } value || value.Id != form.Data.Id) continue;
            part.Set(_working, Copy(value));
            _changed.Add(op);
            _recovered.Remove(op);
            merged = true;
        }
        if (merged) _working.Note = _local.Note;
        SyncEntryType();
        return merged;
    }

    public Task ContinueAsync() => draft.ExclusiveAsync(() =>
    {
        Feedback = !MergeDraft() ? "草稿版本已变化或分区仍只读，请展开本地内容对照。"
            : _local.Revisions.Count == 0 ? "已恢复本次提交说明。" : "已恢复版本匹配的可编辑分区。";
        return Task.CompletedTask;
    });

    public Task KeepInputAsync(Operation op) => draft.ExclusiveAsync(async () =>
    {
        if (Locked(op) || !_conflicts.Remove(op, out var state)) return;
        _states[op] = state;
        _changed.Add(op);
        await draft.SaveSectionsNowAsync();
        Feedback = $"已保留{layout[op].Label}中的输入，提交时会对照最新版本。";
    });

    public Task UseCurrentAsync(Operation op) => draft.ExclusiveAsync(async () =>
    {
        if (Locked(op)) return;
        var part = layout[op];
        if (_conflicts.Remove(op, out var state)) _states[op] = state;
        part.Set(_working, Copy(part.Get(form.Data)));
        SyncEntryType();
        _recovered.Remove(op);
        _changed.Add(op);
        await draft.SaveSectionsNowAsync();
    });

    private async Task SaveAsync(EditDraftStore store, string key, CancellationToken token)
    {
        foreach (var part in layout.Sections)
        {
            var op = part.Operation;
            if (Locked(op)) continue;
            var value = part.Get(_working);
            if (Text(value) != Text(part.Get(_initial))) _changed.Add(op);
            if (!_changed.Contains(op)) continue;
            part.Write(_local.Parts, Copy(value));
            _local.Revisions[op] = _states[op].Revision;
        }
        if (_working.Note != _initial.Note || _changed.Count > 0) _local.Note = _working.Note;
        if (_changed.Count > 0)
        {
            _local.Mode = form.Mode;
            _local.GroupRevision = form.GroupRevision;
        }
        if (HasLocal) await store.WriteAsync(key, _local, token);
        else await store.RemoveAsync(key, token);
    }

    public Task RefreshAsync() => draft.ExclusiveAsync(async () =>
    {
        await draft.SaveSectionsNowAsync();
        _pendingReview = false;
        await RefreshCoreAsync(false);
    });

    private async Task<HashSet<Operation>> RefreshCoreAsync(bool submitting)
    {
        var latest = await load(true);
        draft.Token.ThrowIfCancellationRequested();
        if (form.Mode != latest.Mode || form.GroupRevision != latest.GroupRevision)
            throw new InvalidOperationException("创建组已变化，请重新加载并核对草稿。");
        var allowed = _states.Keys.Where(op => !Locked(op) && !Conflict(op)).ToHashSet();
        var lockChanged = latest.Sections.Any(s => (s.State == EditState.Locked) != Locked(s.Operation));
        if (lockChanged || _confirmed.Count > 0 || _recheck.Count > 0 || !submitting)
        {
            var fresh = await load(false);
            draft.Token.ThrowIfCancellationRequested();
            if (fresh.Mode != form.Mode || fresh.GroupRevision != form.GroupRevision)
                throw new InvalidOperationException("创建组已变化，请重新加载并核对草稿。");
            foreach (var state in fresh.Sections)
            {
                var op = state.Operation;
                var part = layout[op];
                var transition = (state.State == EditState.Locked) != Locked(op);
                var confirmed = _confirmed.Remove(op);
                var recheck = _recheck.Remove(op);
                if (!transition && !confirmed && !recheck && (submitting || state.Revision == _states[op].Revision)) continue;
                allowed.Remove(op);
                part.Set(form.Data, Copy(part.Get(fresh.Data)));
                if (form.Recovery != null && fresh.Recovery != null)
                    part.Write(form.Recovery.Parts, confirmed ? null! : part.Read(fresh.Recovery.Parts));
                if (transition || confirmed || Locked(op))
                {
                    _states[op] = state;
                    _conflicts.Remove(op);
                    if (!confirmed) ApplyInitial(part, fresh);
                    else part.Set(_working, Copy(part.Get(form.Data)));
                    part.Set(_initial, Copy(part.Get(_working)));
                    _changed.Remove(op);
                    if (transition) _pendingReview = true;
                    continue;
                }
                // 网络结果未知或其他窗口更新了内容。保留输入和原版本，直到作者看过新版本。
                if (state.Revision != _states[op].Revision)
                {
                    _conflicts[op] = state;
                    var restored = fresh.Recovery == null ? null : part.Read(fresh.Recovery.Parts);
                    part.Set(_initial, Copy(restored ?? part.Get(fresh.Data)));
                }
                _pendingReview = true;
            }
            SyncEntryType();
            form.Warnings = fresh.Warnings;
        }
        _pendingReview |= _conflicts.Count > 0;
        if (!submitting)
        {
            if (_pendingReview)
            {
                Feedback = "分区状态已更新，请核对变更。未提交的输入可在对应分区查看。";
                toast.Show("分区状态已更新", "请核对变更，未提交的输入可在对应分区查看。", "warning");
            }
            else
            {
                Feedback = null;
                toast.Show("分区状态已刷新", null, "info");
            }
        }
        else if (_pendingReview)
        {
            Feedback = "分区状态已更新，请核对变更。未提交的输入可在对应分区查看。";
        }
        return allowed;
    }

    public async Task<long?> SubmitAsync()
    {
        InvalidPart = null;
        _pendingReview = false;
        await draft.SaveSectionsNowAsync();
        var allowed = await RefreshCoreAsync(true);
        if (allowed.Count == 0 || !CanSubmit)
        {
            toast.Show("本次未提交", Feedback ?? "请等待分区解锁。", "warning");
            return null;
        }
        foreach (var part in layout.Sections.Where(s => allowed.Contains(s.Operation)))
        {
            var validation = part.Get(_working).Validate();
            if (!validation.Successful)
            {
                InvalidPart = part.Operation;
                Feedback = $"{part.Label}校验失败。{validation.Error}";
                toast.Show(part.Label, validation.Error ?? "请检查该分区。", "error");
                return null;
            }
        }

        var batch = new EditSubmission(form.Mode, form.GroupRevision, _states.Values.ToList(), allowed);
        var payload = Clone(_working);
        foreach (var part in layout.Sections.Where(s => allowed.Contains(s.Operation)))
            part.Get(payload).Note = payload.Note;
        var result = await send(payload, batch);
        if (draft.IsDisposed) return null;
        var messages = new List<string>();
        var success = batch.Results.Where(r => r.Successful).ToList();
        foreach (var r in success)
        {
            var part = layout[r.Operation];
            if (_changed.Remove(r.Operation))
            {
                _local.Revisions.Remove(r.Operation);
                part.Write(_local.Parts, null!);
            }
            _recovered.Remove(r.Operation);
            if (form.Recovery != null) part.Write(form.Recovery.Parts, null!);
            part.Set(_initial, Copy(part.Get(_working)));
            part.Set(form.Data, Copy(part.Get(_working)));
            if (r.Outcome != "Unchanged") _confirmed.Add(r.Operation);
        }
        if (result.Success && _local.Revisions.Count == 0 && !_pendingReview)
            _initial.Note = _working.Note = _local.Note = null;
        foreach (var r in batch.Results.Where(r => r.Code is "UNCERTAIN" or "SECTION_LOCKED" or "SECTION_CHANGED"))
            _recheck.Add(r.Operation);
        foreach (var group in success.Where(r => r.Outcome != "Unchanged").GroupBy(r => r.Outcome))
            messages.Add(string.Join("、", group.Select(r => layout[r.Operation].Label)) +
                (group.Key == "Pending" ? "已提交审核。" : "已直接生效。"));
        if (!result.Success) messages.Add(result.Error?.Message ?? "部分提交失败。");
        if (_pendingReview) messages.Add("分区状态已变化，请核对未提交的分区。");
        if (messages.Count == 0) messages.Add("没有需要提交的修改。");
        Feedback = string.Join(" ", messages);
        if (result.Success && !_pendingReview && !HasLocal)
        {
            await draft.CompleteAsync();
            toast.Show("提交结果", Feedback, "success");
            return result.Data;
        }
        await draft.SaveSectionsNowAsync();
        toast.Show("提交结果", Feedback, result.Success ? "info" : "warning");
        if ((_confirmed.Count > 0 || _recheck.Count > 0) && form.Mode == EditMode.Existing)
        {
            var feedback = Feedback;
            await RefreshCoreAsync(true);
            Feedback = feedback + (_pendingReview ? " 请核对发生变化的分区。" : "");
        }
        return null;
    }
}
