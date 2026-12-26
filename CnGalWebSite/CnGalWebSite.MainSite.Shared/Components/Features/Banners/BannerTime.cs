namespace CnGalWebSite.MainSite.Shared.Components.Features.Banners;

internal static class BannerTime
{
    // SDK dates are local instants. datetime-local fields represent Beijing wall time.
    public static DateTime? Beijing(DateTime? value) => value is DateTime instant
        ? DateTime.SpecifyKind(instant.ToUniversalTime().AddHours(8), DateTimeKind.Unspecified) : null;

    public static DateTime? Utc(DateTime? value) => value is DateTime local
        ? DateTime.SpecifyKind(local.AddHours(-8), DateTimeKind.Utc) : null;
}
