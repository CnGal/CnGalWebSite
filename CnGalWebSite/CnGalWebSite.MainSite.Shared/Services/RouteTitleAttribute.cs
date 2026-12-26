using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace CnGalWebSite.MainSite.Shared.Services;

/// <summary>关闭预渲染的页面由静态路由器输出标题，无需等待交互连接。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RouteTitleAttribute(string title) : Attribute
{
    public string Title { get; } = title;
    public string? EditTitle { get; set; }

    public static string? Resolve(RouteData route)
    {
        var metadata = route.PageType.GetCustomAttribute<RouteTitleAttribute>();
        if (metadata?.EditTitle is { } editTitle
            && route.RouteValues.TryGetValue("Id", out var value)
            && long.TryParse(value?.ToString(), out var id) && id > 0)
        {
            return editTitle;
        }

        return metadata?.Title;
    }
}
