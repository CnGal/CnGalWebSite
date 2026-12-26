using System.Net.Http.Json;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Models.Files;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Commands;

public sealed class FileCommandService(
    HttpClient httpClient, PublicDataCache publicCache,
    ILogger<FileCommandService> logger) : CommandServiceBase(httpClient, publicCache), IFileCommandService
{
    protected override ILogger Logger => logger;

    public async Task<SdkResult<string>> UploadImageAsync(
        Stream fileStream,
        string fileName,
        ImageAspectType aspectType = ImageAspectType.None,
        bool gallery = false,
        ImageCropRect? cropRect = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var streamContent = new StreamContent(fileStream);
            using var form = new MultipartFormDataContent();
            form.Add(streamContent, "\"files\"", fileName);

            var (x, y) = GetAspectRatio(aspectType);
            var requestUri = $"api/files/Upload?x={x}&y={y}&type=0&gallery={gallery.ToString().ToLowerInvariant()}";
            if (cropRect is not null)
            {
                requestUri += $"&cropX={cropRect.X}&cropY={cropRect.Y}&cropW={cropRect.Width}&cropH={cropRect.Height}";
            }
            using var response = await HttpClient.PostAsync(requestUri, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("图片上传失败。Status={StatusCode}; Path={Path}; BaseAddress={BaseAddress}",
                    (int)response.StatusCode, requestUri, HttpClient.BaseAddress);
                return SdkResult<string>.Fail("FILE_UPLOAD_HTTP_ERROR", $"上传失败（HTTP {(int)response.StatusCode}）");
            }

            var results = await response.Content.ReadFromJsonAsync<List<UploadResultDto>>(cancellationToken: cancellationToken);
            var first = results?.FirstOrDefault();
            if (first is null)
            {
                return SdkResult<string>.Fail("FILE_UPLOAD_EMPTY_RESPONSE", "上传失败，服务未返回结果");
            }

            if (!first.Uploaded || string.IsNullOrWhiteSpace(first.Url))
            {
                return SdkResult<string>.Fail("FILE_UPLOAD_FAILED", first.Error ?? "上传失败");
            }

            return SdkResult<string>.Ok(first.Url);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "图片上传异常。FileName={FileName}; BaseAddress={BaseAddress}", fileName, HttpClient.BaseAddress);
            return SdkFailure.FromException<string>(ex, "FILE_UPLOAD_EXCEPTION", "上传图片时发生异常");
        }
    }

    private static (double x, double y) GetAspectRatio(ImageAspectType type)
    {
        return type switch
        {
            ImageAspectType._1_1 => (1, 1),
            ImageAspectType._16_9 => (460, 215),
            ImageAspectType._9_16 => (9, 16),
            ImageAspectType._4_1A2 => (4, 1.2),
            ImageAspectType.HomeBanner => (2048, 400),
            _ => (0, 0)
        };
    }

    public async Task<SdkResult<AudioUploadResult>> UploadAudioAsync(
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var streamContent = new StreamContent(fileStream);
            using var form = new MultipartFormDataContent();
            form.Add(streamContent, "\"files\"", fileName);

            // type=1 corresponds to UploadFileType.Audio
            var requestUri = "api/files/Upload?type=1";
            using var response = await HttpClient.PostAsync(requestUri, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("音频上传失败。Status={StatusCode}; Path={Path}; BaseAddress={BaseAddress}",
                    (int)response.StatusCode, requestUri, HttpClient.BaseAddress);
                return SdkResult<AudioUploadResult>.Fail("AUDIO_UPLOAD_HTTP_ERROR", $"上传失败（HTTP {(int)response.StatusCode}）");
            }

            var results = await response.Content.ReadFromJsonAsync<List<AudioUploadResponseDto>>(cancellationToken: cancellationToken);
            var first = results?.FirstOrDefault();
            if (first is null)
            {
                return SdkResult<AudioUploadResult>.Fail("AUDIO_UPLOAD_EMPTY_RESPONSE", "上传失败，服务未返回结果");
            }

            if (!first.Uploaded || string.IsNullOrWhiteSpace(first.Url))
            {
                return SdkResult<AudioUploadResult>.Fail("AUDIO_UPLOAD_FAILED", first.Error ?? "上传失败");
            }

            return SdkResult<AudioUploadResult>.Ok(new AudioUploadResult
            {
                Url = first.Url,
                FileName = first.FileName,
                Duration = first.Duration ?? TimeSpan.Zero
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "音频上传异常。FileName={FileName}; BaseAddress={BaseAddress}", fileName, HttpClient.BaseAddress);
            return SdkFailure.FromException<AudioUploadResult>(ex, "AUDIO_UPLOAD_EXCEPTION", "上传音频时发生异常");
        }
    }

    public async Task<SdkResult<string>> TransformImageUrlAsync(
        string url,
        double x = 0,
        double y = 0,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return SdkResult<string>.Fail("FILE_TRANSFORM_EMPTY_URL", "图片链接不能为空");
            }

            var requestUri = $"api/files/linkToImgUrl?url={Uri.EscapeDataString(url)}&x={x}&y={y}&type=0";
            using var response = await HttpClient.PostAsJsonAsync(requestUri, new { }, SdkJsonSerializerOptions.Default, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("图片转存失败。Status={StatusCode}; Path={Path}; BaseAddress={BaseAddress}",
                    (int)response.StatusCode, requestUri, HttpClient.BaseAddress);
                return SdkResult<string>.Fail("FILE_TRANSFORM_HTTP_ERROR", $"图片转存失败（HTTP {(int)response.StatusCode}）");
            }

            var result = await response.Content.ReadFromJsonAsync<UploadResultDto>(SdkJsonSerializerOptions.Default, cancellationToken);
            if (result is null)
            {
                return SdkResult<string>.Fail("FILE_TRANSFORM_EMPTY_RESPONSE", "图片转存失败，服务未返回结果");
            }

            if (!result.Uploaded || string.IsNullOrWhiteSpace(result.Url))
            {
                return SdkResult<string>.Fail("FILE_TRANSFORM_FAILED", result.Error ?? "图片转存失败");
            }

            return SdkResult<string>.Ok(result.Url);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "图片转存异常。Url={Url}; BaseAddress={BaseAddress}", url, HttpClient.BaseAddress);
            return SdkFailure.FromException<string>(ex, "FILE_TRANSFORM_EXCEPTION", "转存图片时发生异常");
        }
    }

    private sealed class UploadResultDto
    {
        public bool Uploaded { get; set; }
        public string? Url { get; set; }
        public string? Error { get; set; }
    }

    private sealed class AudioUploadResponseDto
    {
        public bool Uploaded { get; set; }
        public string? Url { get; set; }
        public string? FileName { get; set; }
        public TimeSpan? Duration { get; set; }
        public string? Error { get; set; }
    }
}
