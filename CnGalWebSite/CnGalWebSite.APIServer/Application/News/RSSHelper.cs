using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DrawingBed.Helper.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace CnGalWebSite.APIServer.Application.News
{
    public class RSSHelper : IRSSHelper
    {
        private static readonly XNamespace DcNamespace = "http://purl.org/dc/elements/1.1/";
        private static readonly XmlReaderSettings SafeXmlReaderSettings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IOptions<BilibiliFeedOptions> _bilibiliFeedOptions;
        private readonly IOptions<HeyBoxFeedOptions> _heyBoxFeedOptions;
        private readonly IOptions<RssOptions> _rssOptions;
        private readonly IFileUploadService _fileUploadService;
        private readonly ILogger<RSSHelper> _logger;

        public RSSHelper(
            IHttpClientFactory httpClientFactory,
            IOptions<BilibiliFeedOptions> bilibiliFeedOptions,
            IOptions<HeyBoxFeedOptions> heyBoxFeedOptions,
            IOptions<RssOptions> rssOptions,
            IFileUploadService fileUploadService,
            ILogger<RSSHelper> logger)
        {
            _httpClientFactory = httpClientFactory;
            _bilibiliFeedOptions = bilibiliFeedOptions;
            _heyBoxFeedOptions = heyBoxFeedOptions;
            _rssOptions = rssOptions;
            _fileUploadService = fileUploadService;
            _logger = logger;
        }

        private HttpClient CreateReadClient() => _httpClientFactory.CreateClient(ApiHttpClients.ExternalRead);

        public async Task<List<OriginalRSS>> GetOriginalWeibo(long id, DateTime fromTime)
        {
            try
            {
                var xmlStr = await CreateReadClient().GetStringAsync(_rssOptions.GetOptional(RssOptions.SectionName).BaseAddress + "weibo/user/" + id);
                var parsed = ParseRssItems(xmlStr, OriginalRSSType.Weibo);
                var model = new List<OriginalRSS>();

                foreach (var weibo in parsed)
                {
                    if (weibo.PublishTime <= fromTime)
                    {
                        break;
                    }

                    model.Add(weibo);
                }

                foreach (var item in model)
                {
                    item.Description = (await _fileUploadService.TransformImagesAsync(item.Description)).Text;
                }

                return model;
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                _logger.LogError(ex, "获取微博动态失败");
                return [];
            }
        }

        public async Task<WeiboUserInfor> GetWeiboUserInfor(long id)
        {
            var xmlStr = await CreateReadClient().GetStringAsync(_rssOptions.GetOptional(RssOptions.SectionName).BaseAddress + "weibo/user/" + id);
            var (name, imageUrl) = ParseWeiboChannelInfo(xmlStr);

            return new WeiboUserInfor
            {
                WeiboId = id,
                WeiboName = name,
                Image = string.IsNullOrWhiteSpace(imageUrl) ? string.Empty : await _fileUploadService.TransformImageAsync(imageUrl),
            };
        }

        public async Task<OriginalRSS> CorrectOriginalWeiboInfor(string Text, long id)
        {
            try
            {
                var xmlStr = await CreateReadClient().GetStringAsync(_rssOptions.GetOptional(RssOptions.SectionName).BaseAddress + "weibo/user/" + id);
                return ParseRssItems(xmlStr, OriginalRSSType.Weibo)
                    .FirstOrDefault(w => !string.IsNullOrEmpty(w.Title) && w.Title.Contains(Text));
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return null;
            }
        }

        public async Task<OriginalRSS> GetOriginalWeibo(long id, string keyWord)
        {
            var xmlStr = await CreateReadClient().GetStringAsync(_rssOptions.GetOptional(RssOptions.SectionName).BaseAddress + "weibo/user/" + id);
            var match = ParseRssItems(xmlStr, OriginalRSSType.Weibo)
                .FirstOrDefault(w => !string.IsNullOrEmpty(w.Link) && w.Link.Contains(keyWord));

            if (match != null)
            {
                match.Description = (await _fileUploadService.TransformImagesAsync(match.Description)).Text;
            }

            return match;
        }

        public async Task<List<OriginalRSS>> GetOriginalBilibili()
        {
            try
            {
                var xmlStr = await CreateReadClient().GetStringAsync(_bilibiliFeedOptions.GetOptional(BilibiliFeedOptions.SectionName).BilibiliFeedAddress);
                // B站动态RSS源时间无序，不再按时间过滤，改由调用方通过链接去重；图床上传移至 NewsService 中去重后执行
                return ParseRssItems(xmlStr, OriginalRSSType.Bilibili);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                _logger.LogError(ex, "获取Bilibili动态失败");
                return [];
            }
        }

        public async Task<List<OriginalRSS>> GetOriginalHeyBox(DateTime fromTime)
        {
            try
            {
                var jsonStr = await CreateReadClient().GetStringAsync(_heyBoxFeedOptions.GetOptional(HeyBoxFeedOptions.SectionName).HeyBoxFeedAddress);
                return ParseHeyBoxJson(jsonStr, fromTime);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                _logger.LogError(ex, "获取小黑盒动态失败");
                return [];
            }
        }

        internal static List<OriginalRSS> ParseRssItems(string xml, OriginalRSSType type)
        {
            var doc = LoadSafeXDocument(xml);
            var channel = doc.Root?.Element("channel");
            if (channel == null)
            {
                return [];
            }

            var items = new List<OriginalRSS>();
            foreach (var item in channel.Elements("item"))
            {
                var author = (string)item.Element("author")
                    ?? (string)item.Element(DcNamespace + "creator")
                    ?? string.Empty;

                items.Add(new OriginalRSS
                {
                    Type = type,
                    PublishTime = ParsePublishTime((string)item.Element("pubDate")),
                    Title = (string)item.Element("title") ?? string.Empty,
                    Author = author,
                    Description = (string)item.Element("description") ?? string.Empty,
                    Link = (string)item.Element("link") ?? string.Empty,
                });
            }

            return items;
        }

        internal static (string Name, string ImageUrl) ParseWeiboChannelInfo(string xml)
        {
            var doc = LoadSafeXDocument(xml);
            var channel = doc.Root?.Element("channel");
            var title = ((string)channel?.Element("title") ?? string.Empty).Replace("的微博", "");
            var imageUrl = (string)channel?.Element("image")?.Element("url") ?? string.Empty;
            return (title, imageUrl);
        }

        internal static List<OriginalRSS> ParseHeyBoxJson(string jsonStr, DateTime fromTime)
        {
            var model = new List<OriginalRSS>();
            using var doc = JsonDocument.Parse(jsonStr);
            var root = doc.RootElement;

            if (!root.TryGetProperty("data", out var dataArray) || dataArray.ValueKind != JsonValueKind.Array)
            {
                return model;
            }

            foreach (var item in dataArray.EnumerateArray())
            {
                var heyBoxPost = new OriginalRSS
                {
                    Type = OriginalRSSType.HeyBox
                };

                if (item.TryGetProperty("create_at", out var createAt))
                {
                    heyBoxPost.PublishTime = ParseHeyBoxTime(createAt.GetString());
                }

                if (heyBoxPost.PublishTime <= fromTime)
                {
                    continue;
                }

                if (item.TryGetProperty("title", out var title))
                {
                    heyBoxPost.Title = title.GetString() ?? string.Empty;
                }

                if (item.TryGetProperty("username", out var username))
                {
                    heyBoxPost.Author = username.GetString() ?? string.Empty;
                }

                if (item.TryGetProperty("description", out var description))
                {
                    heyBoxPost.Description = description.GetString() ?? string.Empty;
                }

                if (item.TryGetProperty("share_url", out var shareUrl))
                {
                    heyBoxPost.Link = shareUrl.GetString() ?? string.Empty;
                }

                if (item.TryGetProperty("imgs", out var imgs))
                {
                    var imgsStr = imgs.GetString();
                    if (!string.IsNullOrWhiteSpace(imgsStr) && imgsStr != "[]")
                    {
                        try
                        {
                            using var imgDoc = JsonDocument.Parse(imgsStr);
                            if (imgDoc.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                var imageUrls = imgDoc.RootElement.EnumerateArray()
                                    .Select(u => u.GetString())
                                    .Where(u => !string.IsNullOrWhiteSpace(u))
                                    .ToList();

                                if (imageUrls.Count > 0)
                                {
                                    heyBoxPost.Description += "\n\n";
                                    foreach (var imgUrl in imageUrls)
                                    {
                                        heyBoxPost.Description += $"<img src=\"{imgUrl}\" />\n";
                                    }
                                }
                            }
                        }
                        catch
                        {
                            // 图片解析失败，忽略
                        }
                    }
                }

                model.Add(heyBoxPost);
            }

            return model;
        }

        private static XDocument LoadSafeXDocument(string xml)
        {
            using var stringReader = new StringReader(xml);
            using var xmlReader = XmlReader.Create(stringReader, SafeXmlReaderSettings);
            return XDocument.Load(xmlReader);
        }

        private static DateTime ParseHeyBoxTime(string raw)
        {
            // 旧源的无时区时间按北京时间解释，不依赖容器 TZ。带偏移量的时间保留原始瞬间。
            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value)
                && value.Kind == DateTimeKind.Unspecified)
            {
                return value.Ticks < TimeSpan.TicksPerHour * 8 ? DateTime.MinValue
                    : new DateTimeOffset(value, TimeSpan.FromHours(8)).UtcDateTime;
            }
            return ParsePublishTime(raw);
        }

        private static DateTime ParsePublishTime(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return DateTime.MinValue;
            }

            if (DateTimeOffset.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var dto))
            {
                return dto.UtcDateTime;
            }

            return DateTime.TryParse(raw, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var fallback)
                ? fallback.ToUniversalTime()
                : DateTime.MinValue;
        }
    }
}
