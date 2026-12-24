using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Peripheries;

namespace CnGalWebSite.SDK.MainSite.Models.PeripheryEdit;

public sealed class PeripheryEditViewModel
{
    public EditFormResponse<CreatePeripheryViewModel>? Form { get; set; }
    public bool IsCreate { get; set; }

    public CreatePeripheryViewModel Data { get; set; } = new();

    public PeripheryEditMetaOptions MetaOptions { get; set; } = new();
}
