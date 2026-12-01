using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface IVideoQueryService
{
    Task<SdkResult<VideoDetailViewModel>> GetVideoDetailAsync(long id, CancellationToken cancellationToken = default, AiContentMode aiMode = AiContentMode.None);
}
