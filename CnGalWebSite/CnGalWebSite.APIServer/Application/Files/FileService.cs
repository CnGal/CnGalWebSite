
using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.APIServer.Application.Helper;
using System.Net.Http.Json;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.Core.Services;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.Models;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Files;
using CnGalWebSite.DrawingBed.Helper.Services;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;
using System.Collections.Concurrent;
using System.Linq;

namespace CnGalWebSite.APIServer.Application.Files
{
    public class FileService : IFileService
    {
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IAppHelper _appHelper;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IFileUploadService _fileUploadService;
        private readonly IOptions<ImageApiOptions> _imageApiOptions;
        private readonly ILogger<FileService> _logger;
        private readonly IRepository<ApplicationUser, string> _userRepository;

        public FileService(IAppHelper appHelper, IOptions<ImageApiOptions> imageApiOptions, IHttpClientFactory httpClientFactory, IRepository<ApplicationUser, string> userRepository,
        IRepository<Article, long> articleRepository, IRepository<Entry, int> entryRepository, ILogger<FileService> logger, IRepository<Video, long> videoRepository, IFileUploadService fileUploadService)
        {
            _appHelper = appHelper;
            _imageApiOptions = imageApiOptions;
            _entryRepository = entryRepository;
            _articleRepository = articleRepository;
            _logger = logger;
            _videoRepository = videoRepository;
            _fileUploadService = fileUploadService;
            _httpClientFactory = httpClientFactory;
            _userRepository = userRepository;
        }

        /// <summary>
        /// 转存图片到公共图床
        /// </summary>
        /// <param name="url"></param>
        /// <returns></returns>
        public async Task<string> TransferDepositFile(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && uri.AbsolutePath.EndsWith(".avif", StringComparison.OrdinalIgnoreCase))
                return null;

            try
            {
                // 带外部上传副作用的 GET，必须走无重试长超时客户端
                var client = _httpClientFactory.CreateClient(ApiHttpClients.DrawingBedUpload);
                var result = await client.GetFromJsonAsync<UploadResult>(_imageApiOptions.GetOptional(ImageApiOptions.SectionName).BaseAddress + "api/files/TransferDepositToTucangCC?url=" + url);

                if (result.Uploaded)
                {
                    return $"{result.Url}?{url}";
                }
                else
                {
                    _logger.LogError("转存图片({img})失败，{msg}", url, result.Error);
                    return null;
                }

            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                _logger.LogError(ex, "转存图片失败：{url}", url);
                throw;
            }
        }

        /// <summary>
        /// 转存指定数量的主图到公共图仓
        /// </summary>
        /// <param name="maxCount"></param>
        /// <returns></returns>
        public async Task TransferMainImagesToPublic(int maxCount)
        {
            var users = await _userRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.PhotoPath) == false && string.IsNullOrWhiteSpace(s.UserName) == false && s.PhotoPath.Contains("?") == false && s.PhotoPath.Contains("default") == false && !s.PhotoPath.ToLower().EndsWith(".avif"))
                .OrderBy(s => s.Id)
                .Take(maxCount).ToListAsync();

            foreach (var item in users)
            {
                try
                {
                    var temp = await TransferDepositFile(item.PhotoPath);
                    if (string.IsNullOrWhiteSpace(temp) == false)
                    {
                        item.PhotoPath = temp;
                        await _userRepository.UpdateAsync(item);
                        _logger.LogInformation("转存 用户 - {name}({id}) 主图到 tucang.cc 图床，链接替换为：{url}", item.UserName, item.Id, item.PhotoPath);
                    }
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存用户 - {Name}({Id}) 主图失败", item.UserName, item.Id);
                }

            }
            _userRepository.Clear();


            var entries = await _entryRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.MainPicture) == false && s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.MainPicture.Contains("?") == false && s.MainPicture.Contains("default") == false && !s.MainPicture.ToLower().EndsWith(".avif"))
                .OrderBy(s => s.Id)
                .Take(maxCount).ToListAsync();

            foreach (var item in entries)
            {
                try
                {
                    var temp = await TransferDepositFile(item.MainPicture);
                    if (string.IsNullOrWhiteSpace(temp) == false)
                    {
                        item.MainPicture = temp;
                        await _entryRepository.UpdateAsync(item);
                        _logger.LogInformation("转存 词条 - {name}({id}) 主图到 tucang.cc 图床，链接替换为：{url}", item.Name, item.Id, item.MainPicture);
                    }
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存词条 - {Name}({Id}) 主图失败", item.Name, item.Id);
                }

            }

            _entryRepository.Clear();

            entries = await _entryRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.Thumbnail) == false && s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.Thumbnail.Contains("?") == false && s.Thumbnail.Contains("default") == false && !s.Thumbnail.ToLower().EndsWith(".avif"))
               .OrderBy(s => s.Id)
               .Take(maxCount).ToListAsync();

            foreach (var item in entries)
            {
                try
                {
                    var temp = await TransferDepositFile(item.Thumbnail);
                    if (string.IsNullOrWhiteSpace(temp) == false)
                    {
                        item.Thumbnail = temp;
                        await _entryRepository.UpdateAsync(item);
                        _logger.LogInformation("转存 词条 - {name}({id}) 缩略图到 tucang.cc 图床，链接替换为：{url}", item.Name, item.Id, item.Thumbnail);
                    }
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存词条 - {Name}({Id}) 缩略图失败", item.Name, item.Id);
                }

            }

            _entryRepository.Clear();


            var articles = await _articleRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.MainPicture) == false && s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.MainPicture.Contains("?") == false && s.MainPicture.Contains("default") == false && !s.MainPicture.ToLower().EndsWith(".avif"))
                .OrderBy(s => s.Id)
               .Take(maxCount).ToListAsync();

            foreach (var item in articles)
            {
                try
                {
                    var temp = await TransferDepositFile(item.MainPicture);
                    if (string.IsNullOrWhiteSpace(temp) == false)
                    {
                        item.MainPicture = temp;
                        await _articleRepository.UpdateAsync(item);
                        _logger.LogInformation("转存 文章 - {name}({id}) 主图到 tucang.cc 图床，链接替换为：{url}", item.Name, item.Id, item.MainPicture);
                    }
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存文章 - {Name}({Id}) 主图失败", item.Name, item.Id);
                }
            }
            _articleRepository.Clear();


            var videos = await _videoRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.MainPicture) == false && s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.MainPicture.Contains("?") == false && s.MainPicture.Contains("default") == false && !s.MainPicture.ToLower().EndsWith(".avif"))
              .OrderBy(s => s.Id)
              .Take(maxCount).ToListAsync();

            foreach (var item in videos)
            {
                try
                {
                    var temp = await TransferDepositFile(item.MainPicture);
                    if (string.IsNullOrWhiteSpace(temp) == false)
                    {
                        item.MainPicture = temp;
                        await _videoRepository.UpdateAsync(item);
                        _logger.LogInformation("转存 视频 - {name}({id}) 主图到 tucang.cc 图床，链接替换为：{url}", item.Name, item.Id, item.MainPicture);
                    }
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存视频 - {Name}({Id}) 主图失败", item.Name, item.Id);
                }
            }

            _videoRepository.Clear();


            var entryPictures = await _entryRepository.GetAll()
                .Include(s => s.Pictures)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                .Where(s => s.Pictures.Any(s => s.Url.Contains("?") == false && s.Url.Contains("default") == false && !s.Url.ToLower().EndsWith(".avif")))
                .OrderBy(s => s.Id)
                .Take(maxCount)
                .ToListAsync();

            foreach (var item in entryPictures)
            {
                try
                {
                    var count = item.Pictures.Count(s => s.Url.Contains('?') == false && s.Url.Contains("default") == false && !s.Url.ToLower().EndsWith(".avif"));
                    foreach (var infor in item.Pictures.Where(s => s.Url.Contains('?') == false && s.Url.Contains("default") == false && !s.Url.ToLower().EndsWith(".avif")))
                    {
                        var temp = await TransferDepositFile(infor.Url);
                        if (string.IsNullOrWhiteSpace(temp) == false)
                        {
                            infor.Url = temp;
                        }
                        else
                        {
                            throw new Exception("转存图片失败");
                        }
                    }

                    await _entryRepository.UpdateAsync(item);
                    _logger.LogInformation("转存 词条 - {name}({id}) 相册到 tucang.cc 图床，总计 {count} 张图片", item.Name, item.Id, count);

                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存 词条 - {name}({id}) 相册失败", item.Name, item.Id);
                }
            }

            _entryRepository.Clear();

            var websitePictures = await _entryRepository.GetAll()
                .Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                .Where(s => s.WebsiteAddInfor != null)
                .Where(s => s.WebsiteAddInfor.Images.Any(s => s.Url.Contains("?") == false && s.Url.Contains("default") == false && !s.Url.ToLower().EndsWith(".avif")))
                .OrderBy(s => s.Id)
                .Take(maxCount)
                .ToListAsync();

            foreach (var item in websitePictures)
            {
                try
                {
                    var count = item.WebsiteAddInfor.Images.Count(s => s.Url.Contains('?') == false && s.Url.Contains("default") == false && !s.Url.ToLower().EndsWith(".avif"));
                    foreach (var infor in item.WebsiteAddInfor.Images.Where(s => s.Url.Contains('?') == false && s.Url.Contains("default") == false && !s.Url.ToLower().EndsWith(".avif")))
                    {
                        var temp = await TransferDepositFile(infor.Url);
                        if (string.IsNullOrWhiteSpace(temp) == false)
                        {
                            infor.Url = temp;
                        }
                        else
                        {
                            throw new Exception("转存图片失败");
                        }
                    }

                    await _entryRepository.UpdateAsync(item);
                    _logger.LogInformation("转存 词条 - {name}({id}) 专题页图片到 tucang.cc 图床，总计 {count} 张图片", item.Name, item.Id, count);

                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "转存 词条 - {name}({id}) 专题页图片失败", item.Name, item.Id);
                }
            }


            _entryRepository.Clear();
        }
    }
}


