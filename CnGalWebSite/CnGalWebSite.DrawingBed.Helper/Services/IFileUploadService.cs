using CnGalWebSite.DrawingBed.Models.DataModels;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using System.IO;
using System.Threading.Tasks;

namespace CnGalWebSite.DrawingBed.Helper.Services
{
    public interface IFileUploadService
    {
        Task<UploadResult> UploadImagesAsync(Stream stream, string fileName, ImageAspectType type, bool gallery, ImageCropRect cropRect = null);

        Task<UploadResult> UploadImagesAsync(byte[] bytes, string fileName, ImageAspectType type, bool gallery);

        Task<UploadResult> UploadAudioAsync(Stream stream, string fileName);

        Task<string> TransformImageAsync(string url, double x = 0, double y = 0);

        Task<TransformImageResult> TransformImagesAsync(string text);
    }
}
