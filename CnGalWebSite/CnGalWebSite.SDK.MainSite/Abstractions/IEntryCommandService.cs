using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.EntryEdit;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface IEntryCommandService
{
    Task<SdkResult<EntryEditViewModel>> GetEntryCreateTemplateAsync(EntryType type = EntryType.Game, CancellationToken cancellationToken = default);
    Task<SdkResult<EntryEditViewModel>> GetEntryEditAsync(int id, CancellationToken cancellationToken = default, long? reEditId = null, bool statesOnly = false);
    Task<SdkResult<EntryEditMetaOptions>> GetEntryEditMetaOptionsAsync(CancellationToken cancellationToken = default);
    Task<GameRoleResult> SubmitGameWithRolesAsync(GameRoleSubmission request, CancellationToken cancellationToken = default);
    Task<SdkResult<long>> SubmitEditAsync(EntryEditRequest request, CancellationToken cancellationToken = default);
    Task<SdkResult<IReadOnlyList<EditInformationModel>>> GetInformationFieldsAsync(EntryType type, CancellationToken cancellationToken = default);
}
