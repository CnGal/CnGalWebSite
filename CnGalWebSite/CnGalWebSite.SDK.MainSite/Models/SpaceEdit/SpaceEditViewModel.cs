using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Space;

namespace CnGalWebSite.SDK.MainSite.Models.SpaceEdit;

/// <summary>
/// 用户编辑页聚合 ViewModel，包含个人资料 + 个人主页两部分数据。
/// </summary>
public sealed class SpaceEditViewModel
{
    [System.Text.Json.Serialization.JsonIgnore]
    public EditRecovery? Recovery { get; set; }

    /// <summary>
    /// 个人资料编辑数据（用户名、头像、签名、隐私设置等）。
    /// </summary>
    public EditUserDataViewModel UserData { get; set; } = new();

    /// <summary>
    /// 个人主页编辑数据（Markdown 正文）。
    /// </summary>
    public EditUserMainPageViewModel MainPage { get; set; } = new();
}
