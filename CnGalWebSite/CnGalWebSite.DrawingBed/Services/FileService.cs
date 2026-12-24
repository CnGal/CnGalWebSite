using Aliyun.OSS;
using CnGalWebSite.DrawingBed.Models.DataModels;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using COSXML;
using COSXML.Auth;
using FFmpeg.NET;
using Newtonsoft.Json.Linq;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using System.Runtime.InteropServices;
using System.Security.Policy;
using System.Text;
using Tweetinvi.Security;
using CnGalWebSite.DrawingBed.Configuration;
using Microsoft.Extensions.Options;

namespace CnGalWebSite.DrawingBed.Services
{
    public class FileService : IFileService
    {
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly FFmpegOptions _ffmpegOptions;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly string _imageTempPath = "";
        private readonly string _audioTempPath = "";
        private readonly ILogger<FileService> _logger;
        private readonly IUploadService _uploadService;
        private readonly IRecordService _recordService;

        public FileService(IHttpClientFactory httpClientFactory, IWebHostEnvironment webHostEnvironment, IOptions<FFmpegOptions> ffmpegOptions, ILogger<FileService> logger, IUploadService uploadService, IRecordService recordService)
        {
            _httpClientFactory = httpClientFactory;
            _webHostEnvironment = webHostEnvironment;
            _ffmpegOptions = ffmpegOptions.Value;
            _logger = logger;
            _uploadService = uploadService;
            _recordService = recordService;

            // 未经校验的文件存放在非公开目录，避免通过静态文件服务直接访问
            _imageTempPath = Path.Combine(_webHostEnvironment.ContentRootPath, "App_Data", "uploads", "images");
            _audioTempPath = Path.Combine(_webHostEnvironment.ContentRootPath, "App_Data", "uploads", "audio");

            Directory.CreateDirectory(_imageTempPath);
            Directory.CreateDirectory(_audioTempPath);
        }

        public async Task<UploadResult> TransferDepositFile(string url, bool gallery, double x = 0, double y = 0, UploadFileType type = UploadFileType.Image, double cropX = 0, double cropY = 0, double cropW = 0, double cropH = 0, CancellationToken cancellationToken = default)
        {
            string pathSaveFile = null;
            string pathAfterRectCrop = null;
            string pathCutFile = null;
            string pathCompressFile = null;
            CutFileResult result = new CutFileResult();
            try
            {

                pathSaveFile = await SaveFileFromUrl(url, type, cancellationToken);
                if (type == UploadFileType.Image)
                {
                    pathAfterRectCrop = CropImageByRect(pathSaveFile, cropX, cropY, cropW, cropH);
                    pathCutFile = CutLocalImage(pathAfterRectCrop, x, y);
                    pathCompressFile = CompressImage(pathCutFile);
                    result.FileSize = (new FileInfo(pathCompressFile)).Length;
                }
                else
                {
                    result = await CutAudioAsync(pathSaveFile);
                    pathCompressFile = result.FileURL;
                }


                var sha1 = GetSHA1(pathCompressFile);

                var model = new UploadResult
                {
                    Uploaded = true,
                    Sha1 = sha1,
                    Url = await _recordService.Get(sha1),
                    FileSize = result.FileSize,
                    OriginalUrl = url,
                    Duration = result.Duration,
                    Type = type,
                };
                if (string.IsNullOrWhiteSpace(model.Url))
                {
                    model.Url = await UploadLocalFileToServer(pathCompressFile, sha1, type, gallery);
                    await _recordService.Add(model);
                }

                return model;
            }
            catch (UnknownImageFormatException)
            {
                return new UploadResult { Uploaded = false, OriginalUrl = url, Error = "不支持的图片格式，保留原地址" };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "外部链接转存失败");
                throw;
            }
            finally
            {
                DeleteFile(pathSaveFile);
                DeleteFile(pathAfterRectCrop);
                DeleteFile(pathCutFile);
                DeleteFile(pathCompressFile);
            }
        }

        public async Task<UploadResult> UploadFormFile(IFormFile file, bool gallery, double x = 0, double y = 0, UploadFileType type = UploadFileType.Image, double cropX = 0, double cropY = 0, double cropW = 0, double cropH = 0)
        {
            string pathSaveFile = null;
            string pathAfterRectCrop = null;
            string pathCompressFile = null;
            string pathCutFile = null;
            CutFileResult result = new CutFileResult();
            try
            {

                pathSaveFile = await SaveFormFile(file, type);

                if (type == UploadFileType.Image)
                {
                    pathAfterRectCrop = CropImageByRect(pathSaveFile, cropX, cropY, cropW, cropH);
                    pathCutFile = CutLocalImage(pathAfterRectCrop, x, y);
                    pathCompressFile = CompressImage(pathCutFile);
                }
                else
                {
                    result = await CutAudioAsync(pathSaveFile);
                    pathCompressFile = result.FileURL;
                }

                var sha1 = GetSHA1(pathCompressFile);

                var model = new UploadResult
                {
                    Uploaded = true,
                    Sha1 = sha1,
                    FileName = file.FileName,
                    Url = await _recordService.Get(sha1),
                    FileSize = (new FileInfo(pathCompressFile)).Length,
                    Duration = result.Duration,
                    Type = type,
                };

                if (string.IsNullOrWhiteSpace(model.Url))
                {
                    model.Url = await UploadLocalFileToServer(pathCompressFile, sha1, type, gallery);
                    //添加文件上传记录
                    await _recordService.Add(model);
                }

                return model;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "上传文件失败：{file}", file.Name);
                throw;
            }
            finally
            {
                DeleteFile(pathSaveFile);
                DeleteFile(pathAfterRectCrop);
                DeleteFile(pathCompressFile);
                DeleteFile(pathCutFile);
            }

        }


        #region 上传文件
        private async Task<string> UploadLocalFileToServer(string filePath, string shar1, UploadFileType type, bool gallery)
        {
            var url = type switch
            {
                UploadFileType.Audio => await _uploadService.UploadToAliyunOSS(filePath, shar1),
                UploadFileType.Image => await _uploadService.UploadToTencentOSS(filePath, shar1),
                _ => null
            };

            if (gallery && type == UploadFileType.Image)
            {
                url = await _uploadService.UploadToTucangCC(filePath,$"{GetSHA1(filePath)}{Path.GetExtension(filePath)}") + "?" + url;
            }

            return url;
        }
        #endregion



        #region 处理文件
        private async Task<string> SaveFormFile(IFormFile file, UploadFileType type)
        {
            UploadFilePolicy.ValidateType(type);
            // 图片格式以内容为准，原扩展名可能与实际格式不一致
            var extension = type == UploadFileType.Image ? ".upload" : UploadFilePolicy.GetAudioExtension(file.FileName);
            var newPath = Path.Combine(type == UploadFileType.Image ? _imageTempPath : _audioTempPath,
                Guid.NewGuid().ToString("N") + extension);
            try
            {
                using (var stream = file.OpenReadStream())
                    await SaveFile(stream, newPath);
                if (type == UploadFileType.Image)
                    return await UploadFilePolicy.NormalizeImageAsync(newPath);
                return newPath;
            }
            catch
            {
                DeleteFile(newPath);
                throw;
            }
            finally
            {
                if (type == UploadFileType.Image)
                    DeleteFile(newPath);
            }
        }

        public async Task<string> SaveFileFromUrl(string url, UploadFileType type, CancellationToken cancellationToken = default)
        {
            UploadFilePolicy.ValidateType(type);
            if (url?.StartsWith("//", StringComparison.Ordinal) == true)
            {
                url = "https:" + url;
            }

            //仅接受 http/https 绝对地址；实际连接及重定向由 AntiSSRF 校验。
            if (Uri.TryCreate(url, UriKind.Absolute, out var requestUri) == false
                || (requestUri.Scheme != Uri.UriSchemeHttp && requestUri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException("不支持的链接");
            }

            using var client = _httpClientFactory.CreateClient("safeOutbound");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // HeadersRead 后 HttpClient.Timeout 不再覆盖正文，使用同一总时限约束整个下载。
            timeout.CancelAfter(client.Timeout);
            using var response = await GetDownloadResponseAsync(client, requestUri, timeout.Token);
            response.EnsureSuccessStatusCode();

            //下载大小限制：防止匿名端点被用于拉取超大文件耗尽存储
            const long maxDownloadBytes = 20 * 1024 * 1024;
            if (response.Content.Headers.ContentLength is long declared && declared > maxDownloadBytes)
            {
                throw new HttpRequestException("远程文件不能超过20 MiB", null, System.Net.HttpStatusCode.RequestEntityTooLarge);
            }

            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var tempName = Guid.NewGuid().ToString("N") + ".upload";

            //保存图片到本地
            var newPath = Path.Combine(type == UploadFileType.Image ? _imageTempPath : _audioTempPath, tempName);
            try
            {
                await SaveFileWithLimit(stream, newPath, maxDownloadBytes, timeout.Token);
                if (type == UploadFileType.Image)
                    return await UploadFilePolicy.NormalizeImageAsync(newPath, timeout.Token);
                return newPath;
            }
            catch
            {
                // 调用者尚未拿到路径，必须在这里清理超限、取消或写入失败的半文件。
                DeleteFile(newPath);
                throw;
            }
            finally
            {
                if (type == UploadFileType.Image)
                    DeleteFile(newPath);
            }
        }

        private static async Task<HttpResponseMessage> GetDownloadResponseAsync(HttpClient client, Uri uri, CancellationToken cancellationToken)
        {
            for (var redirects = 0; ; redirects++)
            {
                var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                try
                {
                    if (redirects == 3 || (int)response.StatusCode is not (300 or 301 or 302 or 303 or 307 or 308)
                        || response.Headers.Location is not Uri location)
                    {
                        return response;
                    }

                    var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
                    // 与 .NET 默认行为一致：保留 HTTP 入口，但拒绝任意一跳 HTTPS 降级。
                    if (uri.Scheme == Uri.UriSchemeHttps && next.Scheme == Uri.UriSchemeHttp)
                    {
                        return response;
                    }
                    if (!string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(next.Fragment))
                    {
                        next = new UriBuilder(next) { Fragment = uri.Fragment }.Uri;
                    }
                    uri = next;
                }
                catch
                {
                    response.Dispose();
                    throw;
                }
                response.Dispose();
            }
        }

        private static async Task SaveFileWithLimit(Stream source, string destinationPath, long maxBytes, CancellationToken cancellationToken)
        {
            using var fs = File.Create(destinationPath);
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw new HttpRequestException("远程文件不能超过20 MiB", null, System.Net.HttpStatusCode.RequestEntityTooLarge);
                }
                await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        public string GetSHA1(string path)
        {
            try
            {
                FileStream file = new FileStream(path, FileMode.Open);
                SHA1 sha1 = new SHA1CryptoServiceProvider();
                byte[] retval = sha1.ComputeHash(file);
                file.Close();

                StringBuilder sc = new StringBuilder();
                for (int i = 0; i < retval.Length; i++)
                {
                    sc.Append(retval[i].ToString("x2"));
                }
                return sc.ToString();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "计算文件Sha1失败");
                throw;
            }
        }

        private static async Task SaveFile(Stream file, string destinationPath)
        {
            using var fs = File.Create(destinationPath);
            await file.CopyToAsync(fs);
            file.Close();
            fs.Close();
        }

        #endregion

        #region 处理音频

        /// <summary>
        /// 裁剪音频并转换格式
        /// </summary>
        /// <param name="oldPath"></param>
        /// <param name="newPath"></param>
        /// <param name="x"></param>
        /// <param name="y"></param>
        private async Task<CutFileResult> CutAudioAsync(string path)
        {
            if (File.Exists(path) == false)
            {
                throw new Exception($"裁剪音频失败，文件不存在：{path}");
            }

            var inputFile = new InputFile(path);
            var outputFile = new OutputFile(Path.Combine(_audioTempPath, Guid.NewGuid().ToString() + ".mp3"));

            var ffmpegPath = RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                   ? $"/usr/bin/ffmpeg"
                   : _ffmpegOptions.Path;
            var ffmpeg = new Engine(ffmpegPath);

            var options = new ConversionOptions();
            options.AudioBitRate = 127000;
            options.ExtraArguments = " -codec:a libmp3lame -qscale:a 5 ";

            var output = await ffmpeg.ConvertAsync(inputFile, outputFile, options, default);

            var duration = TimeSpan.Zero;
            try
            {
                var metaData = await ffmpeg.GetMetaDataAsync(new InputFile(output.FileInfo.FullName), default);
                duration = metaData?.Duration ?? TimeSpan.Zero;
                if (duration <= TimeSpan.Zero)
                {
                    _logger.LogWarning("读取音频时长失败：{url}", output.FileInfo.FullName);
                }
            }
            catch (Exception ex)
            {
                // 时长读取失败不影响上传，也避免调用方拿不到路径而遗留转换后的文件
                _logger.LogWarning(ex, "读取音频时长失败：{url}", output.FileInfo.FullName);
            }

            _logger.LogInformation("成功裁剪音频：{url}", output.FileInfo.FullName);

            return new CutFileResult
            {
                FileURL = output.FileInfo.FullName,
                Duration = duration
            };

        }

        #endregion

        #region 处理图片
        public string CutLocalImage(string path, double x = 0, double y = 0)
        {
            return x == 0 && y == 0 ? path : CutImage(path, x, y);
        }

        /// <summary>
        /// 按归一化矩形坐标裁剪图片（坐标范围 0~1）
        /// </summary>
        private string CropImageByRect(string path, double cropX, double cropY, double cropW, double cropH)
        {
            if (cropW <= 0 || cropH <= 0)
            {
                return path;
            }

            var newPath = Path.Combine(_imageTempPath, Guid.NewGuid() + Path.GetExtension(path));
            using var image = Image.Load(path);
            var sx = Math.Max(0, (int)(cropX * image.Width));
            var sy = Math.Max(0, (int)(cropY * image.Height));
            var sw = Math.Max(1, Math.Min((int)(cropW * image.Width), image.Width - sx));
            var sh = Math.Max(1, Math.Min((int)(cropH * image.Height), image.Height - sy));

            image.Mutate(ctx => ctx.Crop(new Rectangle(sx, sy, sw, sh)));
            image.Save(newPath);
            return newPath;
        }

        public string CompressImage(string path)
        {
            //不再裁剪图片
            return new FileInfo(path).Length > 1024 * 1024 * 1024 ? GetPicThumbnail(path, 0.7) : path;
        }

        /// <summary>
        /// 按比例缩小图片
        /// </summary>
        /// <param name="oldPath"></param>
        /// <param name="newPath"></param>
        /// <param name="proportion"></param>
        private string GetPicThumbnail(string path, double proportion)
        {
            var newPath = Path.Combine(_imageTempPath, Guid.NewGuid().ToString() + Path.GetExtension(path));
            using (var image = Image.Load(path))
            {
                image.Mutate(x => x
                     .Resize((int)(image.Width * proportion), (int)(image.Height * proportion)));
                image.Save(newPath);
                return newPath;
            };
        }

        /// <summary>
        /// 裁剪图片
        /// </summary>
        /// <param name="oldPath"></param>
        /// <param name="newPath"></param>
        /// <param name="x"></param>
        /// <param name="y"></param>
        private string CutImage(string path, double x = 0, double y = 0)
        {
            var newPath = Path.Combine(_imageTempPath, Guid.NewGuid().ToString() + Path.GetExtension(path));

            using (var image = Image.Load(path))
            {
                int linshi_x, linshi_y;

                linshi_x = image.Width;
                linshi_y = (int)(linshi_x / x * y);
                if (image.Height < linshi_y)
                {
                    linshi_y = image.Height;
                    linshi_x = (int)(linshi_y / y * x);
                }


                image.Mutate(x => x
                     //.Resize(linshi_x, linshi_y)
                     .Crop(new Rectangle((image.Width - linshi_x) / 2, (image.Height - linshi_y) / 2, linshi_x, linshi_y)));
                image.Save(newPath);
                return newPath;

            };
        }
        #endregion

        #region 删除文件
        private bool DeleteFiles(string path)
        {
            if (Directory.Exists(path) == false)
            {
                _logger.LogError("要删除的路径不存在");
                return false;
            }
            var dir = new DirectoryInfo(path);
            var files = dir.GetFiles();
            try
            {
                foreach (var item in files)
                {
                    System.IO.File.Delete(item.FullName);
                }
                if (dir.GetDirectories().Length != 0)
                {
                    foreach (var item in dir.GetDirectories())
                    {
                        if (!item.ToString().Contains('$') && (!item.ToString().Contains("Boot")))
                        {
                            // Console.WriteLine(item);

                            _ = DeleteFiles(dir.ToString() + "\\" + item.ToString());
                        }
                    }
                }


                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "删除文件夹失败");
                return false;

            }



        }
        public void DeleteFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "删除文件失败：{url}", path);
            }
        }

        #endregion


    }
}
