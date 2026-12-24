using CnGalWebSite.DrawingBed.Models.DataModels;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using Microsoft.AspNetCore.Components.Forms;
using System.Threading.Tasks;

namespace CnGalWebSite.DrawingBed.Helper.Services
{
    /// <summary>
    /// 为 Blazor 组件提供 <see cref="IBrowserFile"/> 上传便捷扩展，避免 <c>DrawingBed.Helper</c> 传递依赖 Blazor UI 包。
    /// </summary>
    public static class FileUploadServiceExtensions
    {
        public static async Task<UploadResult> UploadImagesAsync(
            this IFileUploadService fileUploadService,
            IBrowserFile file,
            ImageAspectType type,
            bool gallery)
        {
            return await fileUploadService.UploadImagesAsync(file, type, gallery, null);
        }

        public static async Task<UploadResult> UploadImagesAsync(
            this IFileUploadService fileUploadService,
            IBrowserFile file,
            ImageAspectType type,
            bool gallery,
            ImageCropRect cropRect)
        {
            using var stream = file.OpenReadStream(file.Size);
            return await fileUploadService.UploadImagesAsync(stream, file.Name, type, gallery, cropRect);
        }

        public static async Task<UploadResult> UploadAudioAsync(
            this IFileUploadService fileUploadService,
            IBrowserFile file)
        {
            using var stream = file.OpenReadStream(file.Size);
            return await fileUploadService.UploadAudioAsync(stream, file.Name);
        }
    }
}
