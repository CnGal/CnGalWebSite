using System.Text.Json;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.SDK.MainSite.Models.EntryEdit;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

public sealed class GameRoleDraft
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string? LinkedName { get; set; }
    public EstablishEntryViewModel Data { get; set; } = new();
    public EditFormResponse<EstablishEntryViewModel>? Form { get; set; }
    public bool Modified { get; set; }
    public bool Locked(Operation op) => Form?.Sections.Any(s => s.Operation == op && s.State == EditState.Locked) == true;

    public GameEntryChange Change()
    {
        var change = new GameEntryChange { Data = Data, GroupRevision = Form?.GroupRevision,
            RecoveryId = Form?.Recovery?.MainRecordId };
        if (Form == null) return change;
        foreach (var part in EditLayout.Entry.Sections)
        {
            if (Locked(part.Operation)) continue;
            var state = Form.Sections.Single(s => s.Operation == part.Operation);
            if (Form.Recovery?.Targets.Contains(part.Operation) == true ||
                JsonSerializer.Serialize(part.Get(Data), part.ModelType) != JsonSerializer.Serialize(part.Get(Form.Data), part.ModelType))
                change.Revisions[part.Operation] = state.Revision;
        }
        return change;
    }

    public static GameRoleDraft From(EntryEditViewModel source, string? linkedName)
    {
        var data = Clone(source.Data);
        if (source.Form?.Recovery is { } recovered)
            foreach (var part in EditLayout.Entry.Sections)
                if (part.Read(recovered.Parts) is { } restored) part.Set(data, restored);
        if (data.Main.Type != EntryType.Role) throw new InvalidOperationException("所选词条不是角色。");
        data.Type = data.AddInfor.Type = data.Relevances.Type = EntryType.Role;
        // 待审游戏的占位对象尚无名称。关联由服务端按游戏 ID 保留。
        data.Relevances.Games.RemoveAll(g => string.IsNullOrWhiteSpace(g.DisplayName));
        if (source.Form?.Recovery != null) data.Note = source.Form.Recovery.Note;
        return new() { Data = data, Form = source.Form, LinkedName = linkedName };
    }

    internal static T Clone<T>(T source) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(source))!;
}

public sealed class GameRoleDrafts
{
    public List<GameRoleDraft> Items { get; set; } = [];
    public GameRoleDraft? Open { get; set; }
    public string? GroupRevision { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool HasDraft { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool IsLoading { get; internal set; }
    [System.Text.Json.Serialization.JsonIgnore] public Operation? InvalidPart { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? Error { get; set; }
}

public sealed partial class EntryEditSession
{
    public GameRoleDrafts Roles { get; private set; } = new();
    private string? _savedRoles;
    private GameRoleDrafts _originalRoles = new();
    private int _pendingRoleLoads;
    private string RoleKey => Draft.Key + "_GameRoles";

    internal async Task InitializeRolesAsync()
    {
        var initial = new GameRoleDrafts { GroupRevision = Model!.Form?.GroupRevision };
        foreach (var child in Model.Form?.LinkedRoles ?? [])
        {
            var result = await EntryCommandService.GetEntryEditAsync(child.Id, Draft.Token,
                child.Rejected ? child.MainRecordId : null);
            if (!result.Success || result.Data == null) throw new InvalidOperationException($"无法恢复角色 #{child.Id}，请重新加载。");
            initial.Items.Add(GameRoleDraft.From(result.Data, null));
        }
        _originalRoles = initial;
        Roles = GameRoleDraft.Clone(initial);
        var store = new EditDraftStore(LocalStorage);
        GameRoleDrafts? saved = null;
        try { saved = await store.ReadAsync<GameRoleDrafts>(RoleKey, Draft.Token); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Draft.PreserveStoredDraft();
            Roles.HasDraft = true;
            ToastService.Show("无法读取角色草稿，已暂停自动保存", ex.Message, "warning");
        }
        if (saved != null && saved.GroupRevision == initial.GroupRevision &&
            saved.Items.Where(d => d.Form?.GroupRevision != null).Select(d => d.Data.Id).ToHashSet()
                .SetEquals(initial.Items.Select(d => d.Data.Id)))
        {
            Roles = saved;
            Roles.HasDraft = true;
        }
        else if (saved != null)
        {
            Draft.PreserveStoredDraft();
            Roles.HasDraft = true;
            ToastService.Show("角色草稿未自动恢复", "审核状态或角色列表有变化，已保留旧草稿并暂停自动保存。请核对后再丢弃旧草稿。", "warning");
        }

        _savedRoles = JsonSerializer.Serialize(Roles);
        Draft.HasUnsavedRelated = () => JsonSerializer.Serialize(Roles) != _savedRoles;
        Draft.SaveRelated = SaveRolesAsync;
        Draft.ClearRelated = async () =>
        {
            await store.RemoveAsync(RoleKey, Draft.Token);
            Roles = GameRoleDraft.Clone(_originalRoles);
            _savedRoles = JsonSerializer.Serialize(Roles);
        };
    }

    private async Task SaveRolesAsync(CancellationToken token)
    {
        var snapshot = JsonSerializer.Serialize(Roles);
        if (snapshot == _savedRoles) return;
        var store = new EditDraftStore(LocalStorage);
        if (Roles.Items.Count == 0 && Roles.Open == null) await store.RemoveAsync(RoleKey, token);
        else await store.WriteAsync(RoleKey, Roles, token);
        _savedRoles = snapshot;
        Roles.HasDraft = Roles.Items.Count > 0 || Roles.Open != null;
    }

    public async Task OpenRoleAsync(GameRoleDraft? item, int? id = null, string? name = null)
    {
        Roles.Error = null;
        Roles.InvalidPart = null;
        if (item != null) { Roles.Open = GameRoleDraft.Clone(item); return; }
        _pendingRoleLoads++;
        Roles.IsLoading = true;
        Draft.NotifyChanged();
        try
        {
            var result = id.HasValue ? await EntryCommandService.GetEntryEditAsync(id.Value, Draft.Token)
                : await EntryCommandService.GetEntryCreateTemplateAsync(EntryType.Role, Draft.Token);
            if (!result.Success || result.Data == null)
                throw new InvalidOperationException(result.Error?.Message ?? "角色资料读取失败。");
            if (Model?.Data.Main.Type != EntryType.Game) return;
            Roles.Open = GameRoleDraft.From(result.Data, name);
        }
        finally
        {
            _pendingRoleLoads--;
            Roles.IsLoading = _pendingRoleLoads > 0;
            Draft.NotifyChanged();
        }
    }

    public async Task ResetRolePartAsync()
    {
        if (Roles.Open is not { Form.Mode: EditMode.Existing } item || Roles.InvalidPart is not { } op) return;
        var latest = await EntryCommandService.GetEntryEditAsync(checked((int)item.Data.Id), Draft.Token);
        if (latest.Data?.Form is not { Mode: EditMode.Existing } current || current.Data.Main.Type != EntryType.Role)
            throw new InvalidOperationException("无法读取最新角色资料。");
        var part = EditLayout.Entry[op];
        var original = GameRoleDraft.Clone(current.Data);
        part.Set(item.Data, part.Get(original));
        part.Set(item.Form.Data, part.Get(current.Data));
        item.Form.Sections.RemoveAll(s => s.Operation == op);
        item.Form.Sections.Add(current.Sections.Single(s => s.Operation == op));
        item.Form.RelatedGames = current.RelatedGames;
        Roles.Open = GameRoleDraft.Clone(item);
        Roles.InvalidPart = null;
        Roles.Error = null;
        await Draft.SaveNowAsync();
    }

    public async Task FinishRoleAsync(bool next)
    {
        if (Roles.Open is not { } item) return;
        await Draft.FlushInputs();
        var changed = item.Change().Revisions;
        foreach (var part in EditLayout.Entry.Sections)
        {
            if (item.Form != null && !changed.ContainsKey(part.Operation)) continue;
            var validation = part.Get(item.Data).Validate();
            if (validation.Successful && part.Operation == Operation.EstablishTags)
                validation = ValidateTags(item.Data, item.Form?.Data.Tags);
            if (validation.Successful) continue;
            Roles.InvalidPart = part.Operation;
            Roles.Error = $"{part.Label}校验失败。{validation.Error}";
            return;
        }
        item.Modified = changed.Count > 0;
        var name = item.Data.Main.Name.Trim();
        if (Roles.Items.Any(x => x.Key != item.Key && x.Data.Main.Name?.Trim() == name) ||
            Model!.Data.Relevances.Roles.Any(x => x.DisplayName == name && name != item.LinkedName))
        {
            Roles.Error = "该唯一名称已在角色列表中。";
            return;
        }
        var position = Roles.Items.FindIndex(r => r.Key == item.Key);
        if (!item.Modified && item.Form?.Mode == EditMode.Existing)
        {
            if (position >= 0) Roles.Items.RemoveAt(position);
        }
        else if (position >= 0) Roles.Items[position] = item;
        else Roles.Items.Add(item);
        Roles.Open = null;
        Roles.Error = null;
        await Draft.SaveNowAsync();
        if (next) await OpenRoleAsync(null);
    }

    private async Task SubmitWithRolesAsync()
    {
        if (Model!.Data.Main.Type != EntryType.Game || Roles.Open != null)
        {
            ToastService.Show("暂未提交", "请回到游戏类型并完成角色编辑。", "warning");
            return;
        }
        await Draft.SaveSectionsNowAsync();
        var game = new GameEntryChange { Data = Model.Data, Revisions = Sections?.CollectChanges() ?? [],
            GroupRevision = Model.Form?.GroupRevision, RecoveryId = Model.Form?.Recovery?.MainRecordId };
        if (IsCreate || game.Revisions.ContainsKey(Operation.EstablishTags))
        {
            var tags = ValidateTags(Model.Data, Model.Form?.Data.Tags);
            if (!tags.Successful) { ToastService.Show("游戏标签需要修正", tags.Error, "warning"); return; }
        }
        if (IsCreate && Model.Data.Validate() is { Successful: false } invalid)
        {
            ToastService.Show("游戏资料需要修正", invalid.Error, "warning");
            return;
        }
        var request = new GameRoleSubmission { Game = game, Roles = Roles.Items.Select(x => x.Change()).ToList() };
        var result = await EntryCommandService.SubmitGameWithRolesAsync(request, Draft.Token);
        if (Draft.IsDisposed) return;
        if (!result.Successful)
        {
            if (result.RoleIndex is int index && index >= 0 && index < Roles.Items.Count)
            {
                Roles.Open = GameRoleDraft.Clone(Roles.Items[index]);
                Roles.InvalidPart = result.Part;
                Roles.Error = result.Part is { } op ? $"{EditLayout.Entry[op].Label}提交失败。{result.Error}" : result.Error;
            }
            ToastService.Show("本次未确认提交", result.Error ?? "请核对待审核记录后重试。", "error");
            return;
        }
        await Draft.CompleteAsync();
        ToastService.Show("提交成功", "游戏和角色资料已一并提交。", "success");
        NavigationManager.NavigateTo($"/entries/index/{result.GameId}");
    }
}
