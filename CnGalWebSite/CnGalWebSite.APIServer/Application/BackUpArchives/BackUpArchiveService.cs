
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.APIServer.Models;
using CnGalWebSite.Core.Configuration;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.BackUpArchives;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Tag = CnGalWebSite.DataModel.Model.Tag;

namespace CnGalWebSite.APIServer.Application.BackUpArchives
{
    public class BackUpArchiveService : IBackUpArchiveService
    {
        private readonly IRepository<BackUpArchive, long> _backUpArchiveRepository;
        private readonly IRepository<BackUpArchiveDetail, long> _backUpArchiveDetailRepository;
        private readonly IRepository<Entry, long> _entryRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IRepository<Periphery, long> _peripheryRepository;
        private readonly IRepository<Tag, int> _tagRepository;
        private readonly IOptions<BackupArchiveOptions> _backupArchiveOptions;
        private readonly IHttpClientFactory _clientFactory;
        private readonly ILogger<BackUpArchiveService> _logger;
        private readonly IWebHostEnvironment _webHostEnvironment;

        public BackUpArchiveService(IRepository<BackUpArchive, long> backUpArchiveRepository, IRepository<Entry, long> entryRepository, IRepository<Article, long> articleRepository, IOptions<BackupArchiveOptions> backupArchiveOptions, IRepository<Periphery, long> peripheryRepository,
        IHttpClientFactory clientFactory, IRepository<BackUpArchiveDetail, long> backUpArchiveDetailRepository, IWebHostEnvironment webHostEnvironment, IRepository<Tag, int> tagRepository, IRepository<Video, long> videoRepository, ILogger<BackUpArchiveService> logger)
        {
            _backUpArchiveRepository = backUpArchiveRepository;
            _entryRepository = entryRepository;
            _articleRepository = articleRepository;
            _backupArchiveOptions = backupArchiveOptions;
            _clientFactory = clientFactory;
            _logger = logger;
            _backUpArchiveDetailRepository = backUpArchiveDetailRepository;
            _webHostEnvironment = webHostEnvironment;
            _tagRepository = tagRepository;
            _videoRepository = videoRepository;
            _peripheryRepository = peripheryRepository;
        }


        public async Task BackUpArticle(BackUpArchive backUpArchive)
        {
            await BackUpPage(backUpArchive, "https://www.cngal.org/articles/index/" + backUpArchive.ArticleId);
        }

        public async Task BackUpEntry(BackUpArchive backUpArchive, string entryName)
        {
            await BackUpPage(backUpArchive, "https://www.cngal.org/entries/index/" + backUpArchive.EntryId);
        }

        private async Task BackUpPage(BackUpArchive backUpArchive, string url)
        {
            var configuredBase = new Uri(_backupArchiveOptions.GetOptional(BackupArchiveOptions.SectionName).BaseAddress);
            var query = QueryHelpers.ParseQuery(configuredBase.Query);
            var useRelay = query.ContainsKey("url");
            var upstream = new Uri(BackupArchiveOptions.ArchiveSaveBase + url);
            using var client = _clientFactory.CreateClient("backupArchive");
            using var timeout = new CancellationTokenSource(client.Timeout);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var success = false;
            try
            {
                for (int hop = 0; hop <= 5; hop++)
                {
                    // 只信任配置的中转入口；上游重定向也必须重新封装，经同一入口访问。
                    query["url"] = upstream.AbsoluteUri;
                    var requestUri = useRelay
                        ? new Uri(QueryHelpers.AddQueryString(configuredBase.GetLeftPart(UriPartial.Path), query))
                        : upstream;
                    using var response = await client.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        success = true;
                        break;
                    }

                    if (hop == 5 || response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
                        HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect) ||
                        response.Headers.Location is not Uri location)
                        break;

                    if (!Uri.TryCreate(upstream, location, out var next) ||
                        next.Scheme != Uri.UriSchemeHttps || next.Host != "web.archive.org" || next.Port != 443 || next.UserInfo.Length != 0)
                        break;
                    upstream = next;
                }
                if (!success)
                    _logger.LogWarning("归档请求失败或重定向不符合归档策略");
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                _logger.LogError(ex, "归档请求失败");
            }
            await UpdateBackUpInfor(backUpArchive, !success, timer.Elapsed.TotalSeconds);
        }

        public async Task BackUpAllArticles(int maxNum)
        {
            //获取数据
            var articles = new List<BackUpArchive>();
            var tempIndex = await _articleRepository.GetAll().Include(s => s.BackUpArchive).Where(s => s.BackUpArchive == null && string.IsNullOrWhiteSpace(s.Name) == false)
                .OrderBy(s => s.Id)
                .Select(s => s.Id)
                .Take(maxNum).ToListAsync();
            //创建备份记录
            foreach (var item in tempIndex)
            {
                articles.Add(await _backUpArchiveRepository.InsertAsync(new BackUpArchive
                {
                    ArticleId = item
                }));
            }

            //如果没有数据 则查找已经备份过的
            if (articles.Count == 0)
            {
                articles = await _articleRepository.GetAll()
                   .Include(s => s.BackUpArchive).Where(s => s.BackUpArchive != null && (s.BackUpArchive.LastBackUpTime < s.LastEditTime || s.BackUpArchive.IsLastFail == true) && string.IsNullOrWhiteSpace(s.Name) == false)
                    .OrderBy(s => s.Id)
                   .Select(s => s.BackUpArchive)
                   .Take(maxNum).ToListAsync();
            }

            foreach (var item in articles)
            {
                await BackUpArticle(item);
            }

        }

        public async Task BackUpAllEntries(int maxNum)
        {
            //获取数据
            var entries = new List<BackUpArchive>();
            var tempIndex = await _entryRepository.GetAll().Include(s => s.BackUpArchive).Where(s => s.BackUpArchive == null && string.IsNullOrWhiteSpace(s.Name) == false)
                 .OrderBy(s => s.Id)
                .Select(s => s.Id)
                .Take(maxNum).ToListAsync();
            //创建备份记录
            foreach (var item in tempIndex)
            {
                entries.Add(await _backUpArchiveRepository.InsertAsync(new BackUpArchive
                {
                    EntryId = item
                }));
            }

            //如果没有数据 则查找已经备份过的
            if (entries.Count == 0)
            {
                entries = await _entryRepository.GetAll()
                   .Include(s => s.BackUpArchive).Where(s => s.BackUpArchive != null && (s.BackUpArchive.LastBackUpTime < s.LastEditTime || s.BackUpArchive.IsLastFail == true) && string.IsNullOrWhiteSpace(s.Name) == false)
                    .OrderBy(s => s.Id)
                   .Select(s => s.BackUpArchive)
                   .Take(maxNum).ToListAsync();
            }

            foreach (var item in entries)
            {
                await BackUpEntry(item, await _entryRepository.GetAll().Where(s => s.Id == item.EntryId).Select(s => s.Name).FirstOrDefaultAsync());
            }
        }

        private async Task UpdateBackUpInfor(BackUpArchive backUpArchive, bool isFail, double timeUsed)
        {
            //如果成功则写入数据 不成功也要写
            backUpArchive.LastBackUpTime = DateTime.Now.ToCstTime();
            backUpArchive.IsLastFail = isFail;
            backUpArchive.LastTimeUsed = timeUsed;

            backUpArchive = await _backUpArchiveRepository.UpdateAsync(backUpArchive);

            await _backUpArchiveDetailRepository.InsertAsync(new BackUpArchiveDetail
            {
                IsFail = backUpArchive.IsLastFail,
                BackUpTime = backUpArchive.LastBackUpTime,
                TimeUsed = backUpArchive.LastTimeUsed,
                BackUpArchive = backUpArchive,
                BackUpArchiveId = backUpArchive.Id
            });
        }

        public async Task UpdateSitemap()
        {
            var path = Path.Combine(_webHostEnvironment.WebRootPath, "sitemap.xml");
            var entries = await _entryRepository.GetAll().Where(s => !s.IsHidden && !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => new { s.Type, s.LastEditTime, s.Id }).ToListAsync();
            var articles = await SitemapContent.GetArticlesAsync(_articleRepository.GetAll());
            var tags = await SitemapContent.GetTags(_tagRepository.GetAll())
                .Select(s => new { s.LastEditTime, s.Id }).ToListAsync();
            var peripheries = await _peripheryRepository.GetAll().Where(s => !s.IsHidden && !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => new { s.LastEditTime, s.Id }).ToListAsync();
            var videos = await _videoRepository.GetAll().Where(s => !s.IsHidden && !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => new { s.LastEditTime, s.Id }).ToListAsync();

            // 固定页面没有可靠的最后修改日期。关于、组织架构、隐私和更新日志由正式文章地址覆盖。
            static SitemapModel Page(string route, string frequency, string priority, DateTime edited = default) => new()
            {
                Loc = "https://www.cngal.org/" + route,
                ChangeFreq = frequency,
                Priority = priority,
                LastModified = edited == default ? null : edited.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };

            IEnumerable<SitemapModel> Pages()
            {
                yield return Page("", "daily", "1.00");
                yield return Page("data", "weekly", "0.90");
                yield return Page("cv", "weekly", "0.90");
                yield return Page("square", "weekly", "0.90");
                foreach (var item in entries)
                    yield return Page($"entries/index/{item.Id}", "monthly", item.Type == EntryType.Game ? "0.80" : "0.70", item.LastEditTime);
                foreach (var item in articles)
                    yield return Page($"articles/index/{item.Id}", "yearly", "0.65", item.LastEditTime);
                foreach (var item in tags)
                    yield return Page($"tags/index/{item.Id}", "monthly", "0.60", item.LastEditTime);
                foreach (var item in peripheries)
                    yield return Page($"peripheries/index/{item.Id}", "monthly", "0.50", item.LastEditTime);
                foreach (var item in videos)
                    yield return Page($"videos/index/{item.Id}", "monthly", "0.40", item.LastEditTime);
            }

            PublishSitemap(path, Pages());
            _logger.LogInformation("站点地图已更新，词条 {Entries}，文章 {Articles}，标签 {Tags}，周边 {Peripheries}，视频 {Videos}",
                entries.Count, articles.Count, tags.Count, peripheries.Count, videos.Count);
        }

        internal static void PublishSitemap(string path, IEnumerable<SitemapModel> pages)
        {
            // 完成后再替换，查询或写入失败时保留上一次发布的站点地图。
            var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var xml = XmlWriter.Create(temporaryPath, new XmlWriterSettings { Indent = true }))
                {
                    xml.WriteStartDocument();
                    xml.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
                    foreach (var item in pages)
                    {
                        xml.WriteStartElement("url");
                        xml.WriteElementString("loc", item.Loc);
                        if (item.LastModified != null)
                            xml.WriteElementString("lastmod", item.LastModified);
                        xml.WriteElementString("changefreq", item.ChangeFreq);
                        xml.WriteElementString("priority", item.Priority);
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
