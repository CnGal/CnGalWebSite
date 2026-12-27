using System.Text.Json;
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
    Task KeepInputAsync(Operation op);
    bool CanSubmit { get; }
    bool Busy { get; }
    bool HasLocal { get; }
    string? Feedback { get; }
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
    Func<bool, Task<EditFormResponse<T>>> load, Func<T, EditSubmission, Task<SdkResult<long>>> send,
    Func<T, T, Operation, Result?>? validatePart = null)
    : IEditSections where T : BaseEditModel
{
    private readonly Dictionary<Operation, EditSectionState> _states = form.Sections.ToDictionary(s => s.Operation);
    private readonly HashSet<Operation> _recovered = [];
    private readonly HashSet<Operation> _changed = [];
    private readonly HashSet<Operation> _confirmed = [];
    private readonly HashSet<Operation> _recheck = [];
    private readonly Dictionary<Operation, EditSectionState> _conflicts = [];
    private SectionDraft _local = new() { Owner = owner, Mode = form.Mode, GroupRevision = form.GroupRevision };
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
        draft.CaptureSections = CaptureDraft;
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
        if (saved == null) return false;
        if (saved.Owner != owner || saved.Parts == null || saved.Revisions == null) throw new InvalidDataException("草稿身份或格式不匹配");
        if (saved.Revisions.Any(pair => string.IsNullOrWhiteSpace(pair.Value) || !_states.ContainsKey(pair.Key) ||
            layout[pair.Key].Read(saved.Parts)?.Id != form.Data.Id))
            throw new InvalidDataException("草稿分区与当前对象不匹配");
        if (saved.Mode != null && (saved.Mode != form.Mode || saved.GroupRevision != form.GroupRevision))
        {
            draft.PreserveStoredDraft();
            toast.Show("草稿未自动恢复", "草稿对应的创建组已变化。", "warning");
            return true;
        }
        _local = saved;
        return form.Recovery == null && MergeDraft();
    }

    private bool RestorePart(EditSection part)
    {
        var op = part.Operation;
        if (Locked(op) || Conflict(op) || !_local.Revisions.TryGetValue(op, out var revision) ||
            part.Read(_local.Parts) is not { } value || value.Id != form.Data.Id) return false;
        var current = _states[op];
        if (current.Revision != revision)
        {
            // 重编仍以驳回稿为准。普通编辑保留作者输入及原版本，核对前禁止提交这一分区。
            if (form.Recovery != null) return false;
            _conflicts[op] = current;
            _states[op] = current with { Revision = revision };
        }
        part.Set(_working, Copy(value));
        _changed.Add(op);
        _recovered.Remove(op);
        return true;
    }

    private bool MergeDraft()
    {
        // 只有提交说明或至少恢复了一个分区时才带入说明。
        var merged = _local.Revisions.Count == 0 && !string.IsNullOrEmpty(_local.Note);
        foreach (var part in layout.Sections)
            merged |= RestorePart(part);
        if (merged) _working.Note = _local.Note;
        SyncEntryType();
        return merged;
    }

    public Task ContinueAsync() => draft.ExclusiveAsync(() =>
    {
        var merged = MergeDraft();
        Feedback = null;
        if (!merged)
            toast.Show("未恢复草稿", "草稿版本已变化或分区仍只读。", "warning");
        else
            toast.Show("草稿已恢复", _local.Revisions.Count == 0 ? "已恢复本次提交说明。" : "已恢复版本匹配的可编辑分区。", "info");
        return Task.CompletedTask;
    });

    public Task KeepInputAsync(Operation op) => draft.ExclusiveAsync(async () =>
    {
        if (Locked(op) || !_conflicts.Remove(op, out var state)) return;
        _states[op] = state;
        _changed.Add(op);
        await draft.SaveSectionsNowAsync();
        toast.Show("已保留输入", $"已保留{layout[op].Label}中的输入，提交时会对照最新版本。", "info");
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
        toast.Show("已使用当前版本", $"{part.Label}已切换为当前版本。", "info");
    });

    private SectionDraft? CaptureDraft()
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
        return HasLocal ? _local : null;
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
                var lastSeen = _conflicts.GetValueOrDefault(op) ?? _states[op];
                if (!transition && !confirmed && !recheck && (submitting || state.Revision == lastSeen.Revision)) continue;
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
                    if (transition && !confirmed && !Locked(op) && form.Recovery == null)
                        RestorePart(part);
                    if (transition) _pendingReview = true;
                    continue;
                }
                // 网络结果未知或其他窗口更新了内容。保留输入和原版本，直到作者看过新版本。
                if (state.Revision != _states[op].Revision || Conflict(op))
                {
                    if (state.Revision == _states[op].Revision)
                    {
                        _conflicts.Remove(op);
                        _states[op] = state;
                    }
                    else _conflicts[op] = state;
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

    // 联合提交不能沿用单分区部分成功的处理。提交前保留全部输入及其原始版本。
    internal Dictionary<Operation, string> CollectChanges()
    {
        CaptureDraft();
        if (_conflicts.Count != 0 || _local.Revisions.Keys.Any(Locked))
            throw new InvalidOperationException("请先核对有冲突或被锁定的游戏分区。");
        return _changed.Concat(_recovered).Distinct().ToDictionary(op => op, op => _states[op].Revision);
    }

    public async Task<long?> SubmitAsync()
    {
        InvalidPart = null;
        _pendingReview = false;
        await draft.SaveSectionsNowAsync();
        var allowed = await RefreshCoreAsync(true);
        // 类型决定附加信息、关联及可用标签。冲突未解决时不能按本地类型改写这些分区。
        var typeChanged = _working is EstablishEntryViewModel entry && form.Data is EstablishEntryViewModel current &&
            entry.Main.Type != current.Main.Type;
        if (typeChanged &&
            (Conflict(Operation.EstablishMain) || Conflict(Operation.EstablishAddInfor) ||
             Conflict(Operation.EstablishRelevances) || Conflict(Operation.EstablishTags)))
        {
            allowed.Remove(Operation.EstablishMain);
            allowed.Remove(Operation.EstablishAddInfor);
            allowed.Remove(Operation.EstablishRelevances);
            allowed.Remove(Operation.EstablishTags);
        }
        if (allowed.Count == 0 || !CanSubmit)
        {
            toast.Show("本次未提交", Feedback ?? "请等待分区解锁。", "warning");
            return null;
        }
        foreach (var part in layout.Sections.Where(s => allowed.Contains(s.Operation)))
        {
            var validation = part.Get(_working).Validate();
            if (validation.Successful && validatePart?.Invoke(_working, form.Data, part.Operation) is { } extra)
                validation = extra;
            if (!validation.Successful)
            {
                InvalidPart = part.Operation;
                Feedback = $"{part.Label}校验失败。{validation.Error}";
                toast.Show($"{part.Label}校验失败", validation.Error ?? "请检查该分区。", "error");
                return null;
            }
        }

        var batch = new EditSubmission(form.Mode, form.GroupRevision, _states.Values.ToList(), allowed, typeChanged);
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
