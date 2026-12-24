using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Tags;

namespace CnGalWebSite.SDK.MainSite.Models.TagEdit;

public sealed class TagEditRequest
{
    public EditSubmission? Submission { get; set; }
    public bool IsCreate { get; set; }

    public CreateTagViewModel Data { get; set; } = new();
}
