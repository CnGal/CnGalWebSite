using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.DataModel.ViewModel.ThematicPages;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface ITagQueryService
{
    Task<SdkResult<IReadOnlyList<TagTreeModel>>> GetTagTreeAsync(CancellationToken cancellationToken = default);

    Task<SdkResult<TagIndexViewModel>> GetTagDetailAsync(int id, CancellationToken cancellationToken = default, AiContentMode aiMode = AiContentMode.None);

    /// <summary>
    /// 获取 CV 专题页数据
    /// </summary>
    Task<SdkResult<CVThematicPageViewModel>> GetCVThematicPageAsync(CancellationToken cancellationToken = default);
}
