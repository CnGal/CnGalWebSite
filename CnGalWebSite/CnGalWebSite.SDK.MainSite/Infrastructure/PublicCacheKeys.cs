using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.SDK.MainSite.Infrastructure;

internal static class PublicCacheKeys
{
    public static string Detail(string domain, long id, AiContentMode aiMode)
        => $"main-site:{domain}-detail:{id}:{aiMode}";
}
