using System;

namespace CnGalWebSite.DataModel.Model;

public class AiTagRule
{
    public int TagId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Tag Tag { get; set; } = null!;
}
