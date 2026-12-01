using System.Text.Json.Serialization;

namespace CnGalWebSite.DataModel.Sorting;

[JsonConverter(typeof(JsonStringEnumConverter<AiTagRuleSortField>))]
public enum AiTagRuleSortField
{
    TagId,
    Name,
    IsHidden,
    DescendantCount,
    CreatedAtUtc,
}
