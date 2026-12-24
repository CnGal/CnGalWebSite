using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.Extensions;
using Blazored.LocalStorage;
using Microsoft.AspNetCore.Components;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.SDK.MainSite.Models.SpaceEdit;
using CnGalWebSite.DataModel.Helper;
using System.Text.Json;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

public sealed class SpaceEditSession(ISpaceCommandService SpaceCommandService,
    NavigationManager NavigationManager,
    ILocalStorageService LocalStorage,
    ICgToastService ToastService) : IEditSession
{

    public bool IsLoading => Draft.IsLoading;
    public string? LoadErrorMessage { get; private set; }
    public bool IsSubmitting => Draft.IsSubmitting;

    public SpaceEditViewModel? Model { get; private set; }

    public long? ReEditId { get; init; }
    public string? UserId { get; init; }
    public EditRecovery? Recovery { get; private set; }
    public SpaceEditViewModel? PreviousDraft { get; private set; }
    private SpaceEditViewModel? _baseline;
    private string DraftKey => ReEditId.HasValue ? $"ReEdit_{UserId}_space_{ReEditId}" : $"SpaceDraft_Edit_{UserId}";

    public bool HasDraftRecovered => Draft.HasDraftRecovered;
    private SpaceEditViewModel? OriginalData => _baseline ?? Draft.OriginalData;

    private bool _hasAttemptedSubmit;
    private EditDraftController<SpaceEditViewModel>? _draft;
    public EditDraftController<SpaceEditViewModel> Draft => _draft ??= new(
        DraftKey, LocalStorage, ToastService, () => Model, data => Model = data);
    public event Action? Changed { add => Draft.Changed += value; remove => Draft.Changed -= value; }
    public Task InitializeAsync() => Draft.InitializeAsync(LoadCoreAsync);
    public Task LoadDataAsync() => Draft.LoadAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        LoadErrorMessage = null;

        try
        {
            var result = await SpaceCommandService.GetSpaceEditAsync(Draft.Token, ReEditId);

            if (result.Success && result.Data != null)
            {
                Model = result.Data;
                Recovery = result.Data.Recovery;
                _baseline = JsonSerializer.Deserialize<SpaceEditViewModel>(JsonSerializer.Serialize(Model));
                if (Recovery?.Parts.EditUserMain is { } profile)
                {
                    var user = Model.UserData;
                    user.UserName = profile.UserName;
                    user.PersonalSignature = profile.PersonalSignature;
                    user.PhotoName = profile.PhotoName;
                    user.BackgroundName = profile.BackgroundName;
                    user.MBgImageName = profile.MBgImageName;
                    user.SBgImageName = profile.SBgImageName;
                }
                if (Recovery?.Parts.UserMainPage != null) Model.MainPage.MainPage = Recovery.Parts.UserMainPage.MainPage;
                var saved = await Draft.RestoreAsync(result.Data);
                if (saved.UserData?.Id != Model.UserData.Id || saved.MainPage?.Id != Model.MainPage.Id)
                    throw new InvalidDataException("本地草稿的用户与当前账号不符。");
                if (Recovery == null) Model = saved;
                else if (Draft.HasDraftRecovered) PreviousDraft = saved;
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

    public void ContinueDraft()
    {
        if (PreviousDraft?.UserData.Id != Model?.UserData.Id || PreviousDraft == null) return;
        // 旧的重编草稿不携带可靠的设置版本，只恢复审核字段。
        var profile = Model!.UserData;
        var saved = PreviousDraft.UserData;
        profile.UserName = saved.UserName;
        profile.PersonalSignature = saved.PersonalSignature;
        profile.PhotoName = saved.PhotoName;
        profile.BackgroundName = saved.BackgroundName;
        profile.MBgImageName = saved.MBgImageName;
        profile.SBgImageName = saved.SBgImageName;
        Model.MainPage = PreviousDraft.MainPage;
        PreviousDraft = null;
    }

    public async Task DiscardDraft()
    {
        PreviousDraft = null;
        await Draft.DiscardAsync();
    }

    private async Task SubmitCoreAsync()
    {
        if (Model == null) return;

        if (!_hasAttemptedSubmit && OriginalData is not null
            && MarkdownContentComparer.AreEquivalent(Model.MainPage.MainPage, OriginalData.MainPage.MainPage)
            && EditableProfileSnapshot(Model.UserData) == EditableProfileSnapshot(OriginalData.UserData))
        {
            ToastService.Show("没有需要保存的修改", "内容与加载时相同", "info");
            return;
        }

        // 保存资料时也会提交主页，保留仅被编辑器规范化的原始内容。
        if (OriginalData is not null && MarkdownContentComparer.AreEquivalent(Model.MainPage.MainPage, OriginalData.MainPage.MainPage))
        {
            Model.MainPage.MainPage = OriginalData.MainPage.MainPage;
        }

        // 客户端校验
        var birthday = Model.UserData.Birthday;
        var userDataValidation = Model.UserData.Validate();
        if (birthday == OriginalData?.UserData.Birthday) Model.UserData.Birthday = birthday;
        if (!userDataValidation.Successful)
        {
            ToastService.Show("校验失败", userDataValidation.Error ?? "请检查个人资料是否填写正确", "error");
            return;
        }

        var mainPageValidation = Model.MainPage.Validate();
        if (!mainPageValidation.Successful)
        {
            ToastService.Show("校验失败", mainPageValidation.Error ?? "请检查个人主页内容", "error");
            return;
        }

        try
        {
            // Two separate requests can leave the server partly updated even after a reported failure.
            _hasAttemptedSubmit = true;
            var result = await SpaceCommandService.SubmitEditAsync(Model, Draft.Token);
            if (Draft.IsDisposed) return;
            if (result.Success)
            {
                await Draft.CompleteAsync();
                ToastService.Show("保存成功", "修改已提交，部分内容需要审核通过后才会对其他用户可见", "success");
                NavigationManager.NavigateTo($"/space/index/{result.Data}");
            }
            else
            {
                ToastService.Show("提交失败", result.Error?.Message ?? "提交时出现问题", "error");
            }
        }
        catch (OperationCanceledException) when (Draft.Token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            ToastService.Show("发生错误", ex.Message, "error");
        }
    }

    private static string EditableProfileSnapshot(EditUserDataViewModel data) => JsonSerializer.Serialize(new
    {
        UserName = data.UserName ?? "",
        PersonalSignature = data.PersonalSignature ?? "",
        PhotoName = data.PhotoName ?? "",
        BackgroundName = data.BackgroundName ?? "",
        MBgImageName = data.MBgImageName ?? "",
        SBgImageName = data.SBgImageName ?? "",
        data.Birthday,
        data.CanComment,
        data.IsShowGameRecord,
        data.IsShowFavorites,
        SteamIds = data.SteamIds ?? [],
        Ranks = data.Ranks?.OrderBy(rank => rank.Name).Select(rank => new { rank.Name, rank.IsShow })
    });

    public Task Cancel() => Draft.SaveAndLeaveAsync(() =>
    {
        if (Model?.UserData?.Id != null)
        {
            NavigationManager.NavigateTo($"/space/index/{Model.UserData.Id}");
        }
        else
        {
            NavigationManager.NavigateTo("/");
        }
    });

    public Task SubmitAsync() => Draft.SubmitAsync(SubmitCoreAsync);
    public ValueTask DisposeAsync() => Draft.DisposeAsync();
}
