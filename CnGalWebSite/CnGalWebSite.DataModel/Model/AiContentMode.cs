using System.ComponentModel.DataAnnotations;

namespace CnGalWebSite.DataModel.Model;

public enum AiContentMode
{
    [Display(Name = "不处理")]
    None = 0,
    [Display(Name = "屏蔽 AI 生成作品")]
    Hide = 1,
    [Display(Name = "添加遮罩")]
    Mask = 2,
    [Display(Name = "仅展示 AI 生成作品")]
    Only = 3,
}
