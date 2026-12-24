namespace CnGalWebSite.DrawingBed.Models.ViewModels
{
    /// <summary>
    /// 归一化图片裁剪区域（各分量范围 0~1）。
    /// </summary>
    public sealed record ImageCropRect(double X, double Y, double Width, double Height);
}
