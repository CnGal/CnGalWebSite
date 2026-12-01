using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.MainSite.Shared.Components.DesignSystem;

namespace CnGalWebSite.MainSite.Shared.Components.Features.Examine;

/// <summary>内容中心查询参数的容错解析。</summary>
public static class UserCenterQueryState
{
    public const string TabParameter = "tab";
    public const string PageParameter = "page";
    public const string PageSizeParameter = "pageSize";
    public const string SearchParameter = "search";
    public const string SortParameter = "sort";
    public const string DescParameter = "desc";
    public const string UnReviewPageParameter = "unReviewPage";
    public const string PendingPageParameter = "pendingPage";
    public const string EntryPageParameter = "entryPage";
    public const string PreviewPageParameter = "previewPage";
    public const string EditStatusParameter = "status";

    public static readonly string[] TableParameterNames =
        [PageParameter, PageSizeParameter, SearchParameter, SortParameter, DescParameter, EditStatusParameter];

    public static readonly string[] OverviewParameterNames =
        [UnReviewPageParameter, PendingPageParameter, EntryPageParameter, PreviewPageParameter];

    public static string GetTab(string? tab, bool canViewExamineList = false) => tab switch
    {
        "examines" when canViewExamineList => tab,
        "editrecords" or "reviews" or "monitors" => tab,
        _ => "overview"
    };

    public static CgDataTableRequest<ExamineSortField> GetEditTableState(
        string? page, string? pageSize, string? search, string? sort, string? desc) =>
        GetTableState(page, pageSize, search, sort == "ExamineTime" ? nameof(ExamineSortField.PassedTime) : sort, desc,
            ExamineSortField.ApplyTime, ExamineSortField.Id, ExamineSortField.ApplyTime, ExamineSortField.PassedTime);

    public static int GetPage(string? page) => int.TryParse(page, out var value) && value > 0 ? value : 1;

    public static CgDataTableRequest<TSort> GetTableState<TSort>(
        string? page, string? pageSize, string? search, string? sort, string? desc,
        TSort defaultSort, params TSort[] sortableFields) where TSort : struct, Enum
    {
        var size = int.TryParse(pageSize, out var value) && CgDataTableDefaults.PageSizeOptions.Contains(value)
            ? value : CgDataTableDefaults.PageSize;
        var field = Enum.TryParse<TSort>(sort, out var parsed) && sortableFields.Contains(parsed)
            ? parsed : defaultSort;
        return new(GetPage(page), size, field,
            !bool.TryParse(desc, out var descending) || descending,
            string.IsNullOrWhiteSpace(search) ? null : search);
    }
}
