using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Videos;

namespace CnGalWebSite.SDK.MainSite.Models.VideoEdit;

public sealed class VideoEditViewModel
{
    public EditFormResponse<CreateVideoViewModel>? Form { get; set; }
    public bool IsCreate { get; set; }

    public CreateVideoViewModel Data { get; set; } = new();

    public VideoEditMetaOptions MetaOptions { get; set; } = new();
}
