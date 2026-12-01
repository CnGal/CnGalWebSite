using System;
using System.Collections.Generic;

namespace CnGalWebSite.DataModel.ViewModel.Tags;

public class AiTagRuleOverviewModel
{
    public int TagId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsHidden { get; set; }
    public int DescendantCount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public class EditAiTagRuleModel
{
    public int TagId { get; set; }
}

public class AiTagCoverageModel
{
    public int TagId { get; set; }
    public bool IsEffective { get; set; }
    public List<AiTagCoverageItemModel> Tags { get; set; } = [];
}

public class AiTagCoverageItemModel
{
    public int TagId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsHidden { get; set; }
}
