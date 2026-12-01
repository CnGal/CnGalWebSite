using CnGalWebSite.DataModel.Model;
using Microsoft.AspNetCore.Http;

namespace CnGalWebSite.MainSite.Shared.Services;

public interface IAiContentPreferenceService
{
    AiContentMode Mode { get; }
    bool HasChoice { get; }
}

public sealed class AiContentPreferenceService(IHttpContextAccessor httpContextAccessor) : IAiContentPreferenceService
{
    public const string CookieName = "cg-ai-content";
    private readonly string? _value = httpContextAccessor.HttpContext?.Request.Cookies[CookieName];
    public bool HasChoice => TryParse(_value, out _);
    public AiContentMode Mode => TryParse(_value, out var mode) ? mode : AiContentMode.None;

    public static bool TryParse(string? value, out AiContentMode mode)
    {
        mode = value switch
        {
            "v1:hide" => AiContentMode.Hide,
            "v1:mask" => AiContentMode.Mask,
            "v1:only" => AiContentMode.Only,
            _ => AiContentMode.None,
        };
        return value is "v1:hide" or "v1:mask" or "v1:only" or "v1:none";
    }
}
