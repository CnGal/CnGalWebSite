namespace CnGalWebSite.MainSite.Shared.Components.DesignSystem;

public sealed record CgEditNavItem(string Id, string Label, string Icon, CnGalWebSite.DataModel.Model.Operation? Part = null, CnGalWebSite.DataModel.Model.Operation? Secondary = null, bool Recovered = false);
