using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface IEntryPageQueryService
{
    Task<SdkResult<EntryPageModel>> GetAsync(int id, CancellationToken cancellationToken = default, AiContentMode aiMode = AiContentMode.None);
}
