using System.Text.RegularExpressions;

namespace CnGalWebSite.DataModel.Helper;

public static class HeyBoxText
{
    // 仅处理纯文本中的小黑盒表情，保留 [作品名]、[公告] 等正常内容。
    public static string RemoveEmojiMarkers(string text) =>
        Regex.Replace(text, @"\[cube_[\w!]+\]", string.Empty);
}
