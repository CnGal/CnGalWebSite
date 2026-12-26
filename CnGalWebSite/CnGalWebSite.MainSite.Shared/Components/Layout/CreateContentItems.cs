namespace CnGalWebSite.MainSite.Shared.Components.Layout;

internal sealed record CreateContentItem(string Href, string Title, string Description, string Icon, string Tone, string? Role = null);

internal static class CreateContentItems
{
    public static IEnumerable<CreateContentItem> VisibleTo(System.Security.Claims.ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
            ? All.Where(item => item.Role is null || user.IsInRole(item.Role))
            : [];

    private static readonly IReadOnlyList<CreateContentItem> All =
    [
        new("/entries/create", "创建词条", "添加游戏、制作组等", "mdiGamepadVariantOutline", "blue"),
        new("/articles/create", "创建文章", "撰写攻略、评测等", "mdiFileDocumentOutline", "green"),
        new("/tags/create", "创建标签", "建立分类标签", "mdiTagOutline", "amber"),
        new("/videos/create", "发布视频", "分享相关视频", "mdiVideoOutline", "pink"),
        new("/peripheries/create", "创建周边", "添加周边商品信息", "mdiToyBrickOutline", "teal"),
        new("/banners/apply", "申请首页横幅", "为游戏投稿首页轮播图", "mdiViewCarouselOutline", "blue"),
        new("/lotteries/createlottery", "创建抽奖", "发起抽奖活动", "mdiTicketConfirmationOutline", "purple", "Admin")
    ];
}
