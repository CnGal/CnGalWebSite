using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.Extensions;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Examine;

public static class RecordPresentation
{
    public static string Display(RecordPreviewItem item) =>
        string.IsNullOrWhiteSpace(item.DisplayValue) ? item.Value : item.DisplayValue;

    public static bool SupportsHistory(ExaminedNormalListModelType type) => type is
        ExaminedNormalListModelType.Entry or ExaminedNormalListModelType.Article or
        ExaminedNormalListModelType.Tag or ExaminedNormalListModelType.Periphery or
        ExaminedNormalListModelType.Video;

    public static string RecordUrl(ExaminedNormalListModel record) =>
        record.IsPassed == true && SupportsHistory(record.Type)
            ? $"/home/editrecord?ContrastId={record.Id}&Mode=record"
            : $"/examine?Id={record.Id}";

    public static string? ObjectUrl(ExaminedNormalListModelType type, long id, string? userId = null, int? playedGameEntryId = null) => type switch
    {
        ExaminedNormalListModelType.Entry or ExaminedNormalListModelType.HomeBanner => id > 0 ? "/entries/index/" + id : null,
        ExaminedNormalListModelType.PlayedGame => playedGameEntryId > 0 ? "/entries/index/" + playedGameEntryId : null,
        ExaminedNormalListModelType.Article => id > 0 ? "/articles/index/" + id : null,
        ExaminedNormalListModelType.Tag => id > 0 ? "/tags/index/" + id : null,
        ExaminedNormalListModelType.Periphery => id > 0 ? "/peripheries/index/" + id : null,
        ExaminedNormalListModelType.Video => id > 0 ? "/videos/index/" + id : null,
        ExaminedNormalListModelType.FavoriteFolder => id > 0 ? "/favoritefolders/index/" + id : null,
        ExaminedNormalListModelType.User or ExaminedNormalListModelType.UserCertification =>
            string.IsNullOrWhiteSpace(userId) ? null : "/space/index/" + Uri.EscapeDataString(userId),
        _ => null
    };

    public static string? ReEditUrl(Operation operation, long objectId, long recordId, bool? passed,
        string? author, string? currentUser)
    {
        if (passed != false || string.IsNullOrWhiteSpace(currentUser) || currentUser != author || recordId <= 0) return null;
        if (operation is Operation.EditUserMain or Operation.UserMainPage) return $"/space/edit?reEditId={recordId}";
        if (operation == Operation.SubmitHomeBanner) return $"/banners/apply?reEditId={recordId}";
        if (operation == Operation.EditPlayedGameMain) return "#game-record";
        if (objectId <= 0) return null;
        var domain = operation == Operation.EditFavoriteFolderMain ? "favoritefolders" :
            EditLayout.All.SingleOrDefault(l => l.Sections.Any(s => s.Operation == operation))?.Domain;
        return domain == null ? null : $"/{domain}/edit/{objectId}?reEditId={recordId}";
    }

    public static bool CanProcess(ExamineViewModel model) => model.IsAdmin && model.IsPassed is null && model.PrepositionExamineId <= 0;

    public static bool IsCompareMode(string? mode, long? currentId) => mode?.ToLowerInvariant() switch
    {
        "record" => false, "compare" => true, _ => currentId.HasValue
    };

    public static string? ContentUrl(string? url) => HttpUrl(url)
        ?? (url?.StartsWith("/", StringComparison.Ordinal) == true ? url : null);

    public static string? HttpUrl(string? url) => UrlSafety.IsExternalHttpUrl(url) ? UrlSafety.GetSafeHref(url) : null;
}
