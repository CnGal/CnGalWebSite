using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.MainSite.Shared.Components.Features.Banners;
using CnGalWebSite.SDK.MainSite.Abstractions;
using Microsoft.AspNetCore.Components;

namespace CnGalWebSite.MainSite.Shared.Services.Editing;

internal sealed class BannerEditSession(long? reEditId, string userId, IExamineQueryService queries,
    IExamineCommandService commands, NavigationManager navigation, ICgToastService toast) : IEditSession
{
    private readonly CancellationTokenSource _lifetime = new();
    private Dictionary<string, int> _candidates = [];
    private int _selection;
    public event Action? Changed;
    public BaseEditModel Submission { get; } = new();
    public HomeBannerEditModel Draft { get; private set; } = new();
    public EditRecovery? Recovery { get; private set; }
    public BannerGame? Game { get; private set; }
    public string? SelectedGame { get; private set; }
    public string? LoadError { get; private set; }
    public bool Loading { get; private set; } = true;
    public bool Submitting { get; private set; }
    public DateTime? PublishTime
    {
        get => BannerTime.Beijing(Draft.PublishAt);
        set => Draft.PublishAt = BannerTime.Utc(value);
    }

    public async Task InitializeAsync()
    {
        if (reEditId is long id)
        {
            var token = _lifetime.Token;
            var result = await queries.GetExamineDetailAsync(id, token);
            if (token.IsCancellationRequested) return;
            if (result.Data is { IsPassed: false, Banner: { Draft: not null } banner } row && row.UserId == userId)
            {
                Draft = banner.Draft;
                Submission.Note = Draft.Note;
                Recovery = new() { RecordId = id, Comments = row.Comments, Note = row.Note };
                SetGame(banner.Game);
                if (Game != null) SelectedGame = Label(Game);
                else toast.Show("原游戏已不可用，请重新选择。", variant: "warning");
                if (Draft.PublishAt?.ToUniversalTime() <= DateTime.UtcNow)
                {
                    Draft.PublishAt = null;
                    toast.Show("原预约时间已过，已清空。", variant: "warning");
                }
            }
            else LoadError = "无法加载原申请。";
        }
        Loading = false;
    }

    private static string Label(BannerGame game) => $"{game.Name} · #{game.Id}";

    public async Task<IReadOnlyList<string>> SearchAsync(string query, CancellationToken token)
    {
        var result = await queries.SearchBannerGamesAsync(query, token);
        if (token.IsCancellationRequested) return [];
        if (!result.Success) toast.Show(result.Error?.Message ?? "游戏搜索失败，请重试。", variant: "error");
        _candidates = (result.Data ?? []).ToDictionary(Label, game => game.Id);
        return _candidates.Keys.ToArray();
    }

    private void SetGame(BannerGame? game)
    {
        if (string.IsNullOrWhiteSpace(Draft.AltText) || Draft.AltText == Game?.Name)
            Draft.AltText = game?.Name ?? string.Empty;

        Game = game;
    }

    public async Task SelectAsync(string? label)
    {
        var version = ++_selection;
        SelectedGame = label;
        SetGame(null);
        if (label == null || !_candidates.TryGetValue(label, out var id)) return;
        var token = _lifetime.Token;
        var result = await queries.GetBannerGameAsync(id, token);
        if (token.IsCancellationRequested || version != _selection) return;
        SetGame(result.Data);
        if (Game == null)
        {
            SelectedGame = null;
            toast.Show(result.Error?.Message ?? "无法读取游戏词条，请重新选择。", variant: "error");
        }
    }

    public async Task SubmitAsync()
    {
        if (Submitting) return;
        var warning = Game == null ? "请选择游戏词条。"
            : string.IsNullOrWhiteSpace(Draft.Image) ? "请上传横幅。"
            : string.IsNullOrWhiteSpace(Draft.AltText) || Draft.AltText.Length > 160 ? "请填写 160 字以内的图片说明。"
            : Draft.PublishAt?.ToUniversalTime() <= DateTime.UtcNow ? "预约时间须晚于当前时间。"
            : null;
        if (warning != null)
        {
            toast.Show(warning, variant: "warning");
            return;
        }

        Draft.GameEntryId = Game!.Id;
        Draft.Note = Submission.Note;
        Submitting = true;
        var token = _lifetime.Token;
        Changed?.Invoke();
        try
        {
            var result = await commands.SubmitHomeBannerAsync(Draft, token);
            if (token.IsCancellationRequested) return;
            if (result.Success)
            {
                toast.Show("横幅已提交审核", variant: "success");
                navigation.NavigateTo("/usercenter?tab=editrecords");
            }
            else toast.Show(result.Error?.Message ?? "投稿失败，请重试。", variant: "error");
        }
        finally
        {
            Submitting = false;
            if (!token.IsCancellationRequested) Changed?.Invoke();
        }
    }

    public void Cancel() => navigation.NavigateTo("/banners");

    public ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
        return ValueTask.CompletedTask;
    }
}
