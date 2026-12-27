using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.Extensions;
using Blazored.LocalStorage;
using Microsoft.AspNetCore.Components;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.SDK.MainSite.Models.EntryEdit;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Tags;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

public sealed partial class EntryEditSession(IEntryCommandService EntryCommandService,
    ITagQueryService TagQueryService,
    NavigationManager NavigationManager,
    ILocalStorageService LocalStorage,
    ICgToastService ToastService) : IEditSession
{

    public int? Id { get; set; }
    public string? Type { get; set; }

    public string UserId { get; init; } = "";
    public long? ReEditId { get; init; }
    public SectionEditor<EstablishEntryViewModel>? Sections { get; private set; }

    public bool IsCreate => Id is null || Id <= 0;

    public bool IsLoading => Draft.IsLoading;
    public string? LoadErrorMessage { get; private set; }

    public bool IsSubmitting => Draft.IsSubmitting;

    public EntryEditViewModel? Model { get; private set; }

    private string DraftKey => IsCreate ? "EntryDraft_Create" : $"EntryDraft_Edit_{Id}";

    public bool HasDraftRecovered => Draft.HasDraftRecovered || Sections?.HasLocal == true || Roles.HasDraft;

    private EditDraftController<EstablishEntryViewModel>? _draft;
    public EditDraftController<EstablishEntryViewModel> Draft => _draft ??= new(
        DraftKey + "_" + UserId, LocalStorage, ToastService, () => Model?.Data, data => Model!.Data = data);
    public event Action? Changed { add => Draft.Changed += value; remove => Draft.Changed -= value; }
    public Task InitializeAsync() => Draft.InitializeAsync(LoadCoreAsync);
    public Task LoadDataAsync() => Draft.LoadAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        LoadErrorMessage = null;

        try
        {
            SdkResult<EntryEditViewModel> result;
            if (IsCreate && ReEditId.HasValue)
            {
                LoadErrorMessage = "驳回记录需要有效的对象编号。";
                return;
            }
            if (IsCreate)
            {
                var entryType = Enum.TryParse<EntryType>(Type, true, out var t) ? t : EntryType.Game;
                result = await EntryCommandService.GetEntryCreateTemplateAsync(entryType, Draft.Token);
            }
            else
            {
                result = await EntryCommandService.GetEntryEditAsync(Id!.Value, Draft.Token, ReEditId);
            }

            if (result.Success && result.Data != null)
            {
                Model = result.Data;
                Draft.Token.ThrowIfCancellationRequested();
                if (Model.Form is { } form)
                {
                    if (ReEditId != null)
                        Draft.Key = $"ReEdit_{UserId}_entries_{Id}_{form.Recovery.MainRecordId ?? ReEditId}";
                    Sections = new(EditLayout.Entry, form, UserId, Draft, ToastService, async statesOnly =>
                    {
                        var refresh = await EntryCommandService.GetEntryEditAsync(Id!.Value, Draft.Token, ReEditId, statesOnly);
                        return refresh.Data?.Form ?? throw new InvalidOperationException(refresh.Error?.Message ?? "无法刷新分区，请重试。");
                    }, (data, batch) => EntryCommandService.SubmitEditAsync(new() { Data = data, Submission = batch }, Draft.Token),
                    (working, baseline, op) => op == Operation.EstablishTags ? ValidateTags(working, baseline.Tags) : null);
                    Model.Data = await Sections.InitializeAsync();
                }
                else if (IsCreate) Model.Data = await Draft.RestoreAsync(result.Data.Data);
                else throw new InvalidOperationException("编辑服务版本不匹配。");

                if (Model.Data.Main.Type == EntryType.Game)
                    await InitializeRolesAsync();

                var metaTask = EntryCommandService.GetEntryEditMetaOptionsAsync(Draft.Token);
                var tagTreeTask = TagQueryService.GetTagTreeAsync(Draft.Token);
                await Task.WhenAll(metaTask, tagTreeTask);

                var metaResult = metaTask.Result;
                if (metaResult.Success && metaResult.Data != null)
                {
                    Model.MetaOptions = metaResult.Data;
                }

                var tagTreeResult = tagTreeTask.Result;
                if (tagTreeResult.Success && tagTreeResult.Data != null)
                {
                    Model.MetaOptions.TagTreeItems = tagTreeResult.Data;
                }
            }
            else
            {
                LoadErrorMessage = result.Error?.Message ?? "获取编辑数据失败";
            }
        }
        catch (OperationCanceledException) when (Draft.Token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            LoadErrorMessage = "发生未知错误：" + ex.Message;
        }
    }

    public Task DiscardDraft() => Draft.DiscardAsync();

    private Result ValidateTags(EstablishEntryViewModel data, EditEntryTagViewModel? existingTags)
    {
        var options = new EntryTagOptions(Model?.MetaOptions.TagTreeItems ?? [], data.Main.Type);
        var existing = existingTags?.Tags.Select(tag => tag.DisplayName) ?? [];
        var invalid = options.Unavailable(data.Tags.Tags.Select(tag => tag.DisplayName).Except(existing));
        if (invalid.Length == 0) return new() { Successful = true };
        return new()
        {
            Error = options.Root == null
                ? "未能加载当前类型的标签，请刷新页面后重试。"
                : $"请移除或替换不属于「{options.Root.Title}」分类的新增标签「{string.Join("」、「", invalid)}」。"
        };
    }

    private async Task SubmitCoreAsync()
    {
        if (Model == null) return;

        if (Roles.Items.Count != 0 || Roles.Open != null ||
            Model.Data.Main.Type == EntryType.Game && !Model.Data.Relevances.Roles.Select(r => r.DisplayName)
                .SequenceEqual(Model.Form?.Data.Relevances.Roles.Select(r => r.DisplayName) ?? []))
        {
            await SubmitWithRolesAsync();
            return;
        }
        if (Sections != null)
        {
            if (await Sections.SubmitAsync() is long submitted)
                NavigationManager.NavigateTo($"/entries/index/{submitted}");
            return;
        }
        if (!IsCreate) return;
        var tagValidation = ValidateTags(Model.Data, null);
        if (!tagValidation.Successful)
        {
            ToastService.Show("标签校验失败", tagValidation.Error ?? "请检查标签填写是否正确", "error");
            return;
        }
        var validationResult = Model.Data.Validate();
        if (!validationResult.Successful)
        {
            ToastService.Show("校验失败", validationResult.Error ?? "请检查表单是否填写正确", "error");
            return;
        }

        try
        {
            var request = new EntryEditRequest
            {
                IsCreate = IsCreate,
                Data = Model.Data
            };

            var result = await EntryCommandService.SubmitEditAsync(request, Draft.Token);
            if (Draft.IsDisposed) return;
            if (result.Success)
            {
                await Draft.CompleteAsync();
                ToastService.Show("提交成功", "已提交创建申请。", "success");
                NavigationManager.NavigateTo($"/entries/index/{result.Data}");
            }
            else
            {
                ToastService.Show("提交失败", result.Error?.Message ?? "提交审核时出现问题", "error");
            }
        }
        catch (OperationCanceledException) when (Draft.Token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            ToastService.Show("发生错误", ex.Message, "error");
        }
    }

    public Task Cancel() => Draft.SaveAndLeaveAsync(() =>
    {
        if (IsCreate)
        {
            NavigationManager.NavigateTo("/");
        }
        else
        {
            NavigationManager.NavigateTo($"/entries/index/{Id}");
        }
    });

    public Task SubmitAsync() => Draft.SubmitAsync(SubmitCoreAsync);
    public ValueTask DisposeAsync() => Draft.DisposeAsync();
}
