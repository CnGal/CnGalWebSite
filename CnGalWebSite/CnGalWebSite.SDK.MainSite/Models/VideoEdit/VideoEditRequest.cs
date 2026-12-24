using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Videos;

namespace CnGalWebSite.SDK.MainSite.Models.VideoEdit;

public sealed class VideoEditRequest
{
    public EditSubmission? Submission { get; set; }
    public bool IsCreate { get; set; }

    public CreateVideoViewModel Data { get; set; } = new();
}
