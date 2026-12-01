using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface IArticleQueryService
{
    Task<SdkResult<ArticleDetailViewModel>> GetArticleDetailAsync(long id, CancellationToken cancellationToken = default, AiContentMode aiMode = AiContentMode.None);
}
