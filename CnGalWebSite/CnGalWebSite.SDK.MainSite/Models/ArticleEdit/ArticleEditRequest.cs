using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Articles;

namespace CnGalWebSite.SDK.MainSite.Models.ArticleEdit;

public sealed class ArticleEditRequest
{
    public EditSubmission? Submission { get; set; }
    public bool IsCreate { get; set; }

    public CreateArticleViewModel Data { get; set; } = new();
}
