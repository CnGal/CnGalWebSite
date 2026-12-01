using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;

namespace CnGalWebSite.SDK.MainSite.Queries;

internal static class PendingEditSections
{
    public static Operation[] From(params (EditState State, Operation Operation)[] sections) =>
        sections.Where(section => section.State == EditState.Preview)
            .Select(section => section.Operation)
            .ToArray();
}
