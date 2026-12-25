using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Editing;

namespace CnGalWebSite.SDK.MainSite.Models;

public sealed record SectionOutcome(Operation Operation, string? Outcome, string? Code = null, string? Error = null)
{
    public bool Successful => Outcome is "Unchanged" or "Pending" or "Applied";
}

public sealed class EditSubmission(EditMode mode, string? groupRevision, IReadOnlyList<EditSectionState> sections,
    IReadOnlySet<Operation> allowed, bool? mainTypeChanged = null)
{
    public EditMode Mode { get; } = mode;
    public string? GroupRevision { get; } = groupRevision;
    public IReadOnlyList<EditSectionState> Sections { get; } = sections;
    public IReadOnlySet<Operation> Allowed { get; } = allowed;
    public bool? MainTypeChanged { get; } = mainTypeChanged;
    public IReadOnlyList<SectionOutcome> Results { get; internal set; } = [];
}
