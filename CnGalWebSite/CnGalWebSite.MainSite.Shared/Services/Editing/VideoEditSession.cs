using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.Extensions;
using Blazored.LocalStorage;
using Microsoft.AspNetCore.Components;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.ViewModel.Videos;
using CnGalWebSite.SDK.MainSite.Models.VideoEdit;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

public sealed class VideoEditSession(IVideoCommandService VideoCommandService,
    NavigationManager NavigationManager,
    ILocalStorageService LocalStorage,
    ICgToastService ToastService) : IEditSession
{

    public long? Id { get; set; }

    public string UserId { get; init; } = "";
    public long? ReEditId { get; init; }
    public SectionEditor<CreateVideoViewModel>? Sections { get; private set; }

    public bool IsCreate => Id is null or <= 0;

    public bool IsLoading => Draft.IsLoading;
    public string? LoadErrorMessage { get; private set; }

    public bool IsSubmitting => Draft.IsSubmitting;

    public VideoEditViewModel? Model { get; private set; }

    private string DraftKey => IsCreate ? "VideoDraft_Create" : $"VideoDraft_Edit_{Id}";

    public bool HasDraftRecovered => Draft.HasDraftRecovered || Sections?.HasLocal == true;

    private EditDraftController<CreateVideoViewModel>? _draft;
    public EditDraftController<CreateVideoViewModel> Draft => _draft ??= new(
        DraftKey + "_" + UserId, LocalStorage, ToastService, () => Model?.Data, data => Model!.Data = data);
    public event Action? Changed { add => Draft.Changed += value; remove => Draft.Changed -= value; }
    public Task InitializeAsync() => Draft.InitializeAsync(LoadCoreAsync);
    public Task LoadDataAsync() => Draft.LoadAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        LoadErrorMessage = null;

        try
        {
            SdkResult<VideoEditViewModel> result;
            if (IsCreate && ReEditId.HasValue)
            {
                LoadErrorMessage = "驳回记录需要有效的对象编号。";
                return;
            }
            if (IsCreate)
            {
                result = await VideoCommandService.GetVideoCreateTemplateAsync(Draft.Token);
            }
            else
            {
                result = await VideoCommandService.GetVideoEditAsync(Id!.Value, Draft.Token, ReEditId);
            }

            if (result.Success && result.Data != null)
            {
                Model = result.Data;
                Draft.Token.ThrowIfCancellationRequested();
                if (Model.Form is { } form)
                {
                    if (ReEditId != null)
                        Draft.Key = $"ReEdit_{UserId}_videos_{Id}_{form.Recovery.MainRecordId ?? ReEditId}";
                    Sections = new(EditLayout.Video, form, UserId, Draft, ToastService, async statesOnly =>
                    {
                        var refresh = await VideoCommandService.GetVideoEditAsync(Id!.Value, Draft.Token, ReEditId, statesOnly);
                        return refresh.Data?.Form ?? throw new InvalidOperationException(refresh.Error?.Message ?? "无法刷新分区，请重试。");
                    }, (data, batch) => VideoCommandService.SubmitEditAsync(new() { Data = data, Submission = batch }, Draft.Token));
                    Model.Data = await Sections.InitializeAsync();
                }
                else if (IsCreate) Model.Data = await Draft.RestoreAsync(result.Data.Data);
                else throw new InvalidOperationException("编辑服务版本不匹配。");

                // 加载候选列表
                var metaResult = await VideoCommandService.GetVideoEditMetaOptionsAsync(Draft.Token);
                if (metaResult.Success && metaResult.Data != null)
                {
                    Model.MetaOptions = metaResult.Data;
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

    private async Task SubmitCoreAsync()
    {
        if (Model == null) return;

        if (Sections != null)
        {
            if (await Sections.SubmitAsync() is long submitted)
                NavigationManager.NavigateTo($"/videos/index/{submitted}");
            return;
        }
        if (!IsCreate) return;
        var validationResult = Model.Data.Validate();
        if (!validationResult.Successful)
        {
            ToastService.Show("校验失败", validationResult.Error ?? "请检查表单是否填写正确", "error");
            return;
        }

        try
        {
            var request = new VideoEditRequest
            {
                IsCreate = IsCreate,
                Data = Model.Data
            };

            var result = await VideoCommandService.SubmitEditAsync(request, Draft.Token);
            if (Draft.IsDisposed) return;
            if (result.Success)
            {
                await Draft.CompleteAsync();
                NavigationManager.NavigateTo($"/videos/index/{result.Data}");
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
            NavigationManager.NavigateTo($"/videos/index/{Id}");
        }
    });

    public Task SubmitAsync() => Draft.SubmitAsync(SubmitCoreAsync);
    public ValueTask DisposeAsync() => Draft.DisposeAsync();
}
