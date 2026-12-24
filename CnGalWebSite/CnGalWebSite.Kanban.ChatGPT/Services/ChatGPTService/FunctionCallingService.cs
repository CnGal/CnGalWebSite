using CnGalWebSite.Core.Services;
using CnGalWebSite.DataModel.Application.Search.Dtos;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.Extensions;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Models.Functions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services.ChatGPTService
{
    public interface IFunctionCallingService
    {
        IReadOnlyList<AITool> GetAiTools();
    }

    public sealed class FunctionCallingService : IFunctionCallingService
    {
        public static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly ILogger<FunctionCallingService> _logger;
        private readonly IHttpService _httpService;
        private readonly string _apiUrl;
        private readonly IReadOnlyList<AITool> _tools;

        public FunctionCallingService(
            ILogger<FunctionCallingService> logger,
            IOptions<CnGalApiOptions> cnGalApiOptions,
            IHttpService httpService)
        {
            _logger = logger;
            _httpService = httpService;
            _apiUrl = cnGalApiOptions.Value.BaseAddress;

            var entryDescription = $"获取词条详情，其中包含关联条目，可以通过Id再次获取关联条目的详情。\"{string.Join(",", SearchInputModel.GetEntryTypes().Skip(1).Select(s => s.GetDisplayName()))}\"都属于词条。";
            var articleDescription = $"获取文章详情，其中包含关联条目，可以通过Id再次获取关联条目的详情。\"{string.Join(",", SearchInputModel.GetArticleTypes().Skip(1).Select(s => s.GetDisplayName()))}\"都属于文章";

            _tools =
            [
                AIFunctionFactory.Create(SearchCnGalAsync, "search_cngal", "搜索CnGal资料站中的游戏、文章等内容"),
                AIFunctionFactory.Create(GetEntryAsync, "get_entry", entryDescription),
                AIFunctionFactory.Create(GetArticleAsync, "get_article", articleDescription),
                AIFunctionFactory.Create(GetLatestGamesAsync, "get_latest_games", "获取最近发售的游戏"),
                AIFunctionFactory.Create(GetLatestDemoGamesAsync, "get_latest_demo_games", "获取最近试玩的游戏"),
                AIFunctionFactory.Create(GetUpcomingGamesAsync, "get_upcoming_games", "获取即将发售的游戏"),
                AIFunctionFactory.Create(GetNewsAsync, "get_news", "获取CnGal资料站收录的制作组/STAFF的最新动态"),
            ];
        }

        public IReadOnlyList<AITool> GetAiTools() => _tools;

        private static int ExtractIdFromUrl(string? url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return 0;
            }

            var parts = url.Split('/');
            return parts.Length > 0 && int.TryParse(parts[^1], out var id) ? id : 0;
        }

        private async Task<string> GetLatestGamesAsync()
        {
            _logger.LogInformation("调用函数：{FunctionName}", "get_latest_games");
            var result = await _httpService.GetAsync<List<PublishedGameItemModel>>($"{_apiUrl}api/home/ListPublishedGames");

            if (result == null || result.Count == 0)
            {
                return "最近没有发售的游戏";
            }

            return JsonSerializer.Serialize(result.Select(s => new
            {
                s.Name,
                s.BriefIntroduction,
                s.Tags,
                id = ExtractIdFromUrl(s.Url)
            }), _jsonOptions);
        }

        private async Task<string> GetLatestDemoGamesAsync()
        {
            _logger.LogInformation("调用函数：{FunctionName}", "get_latest_demo_games");
            var result = await _httpService.GetAsync<List<RecentlyDemoGameItemModel>>($"{_apiUrl}api/home/ListRecentlyDemoGames");

            if (result == null || result.Count == 0)
            {
                return "最近没有试玩的游戏";
            }

            return JsonSerializer.Serialize(result.Select(s => new
            {
                s.Name,
                s.BriefIntroduction,
                s.Tags,
                id = ExtractIdFromUrl(s.Url)
            }), _jsonOptions);
        }

        private async Task<string> GetUpcomingGamesAsync()
        {
            _logger.LogInformation("调用函数：{FunctionName}", "get_upcoming_games");
            var result = await _httpService.GetAsync<List<UpcomingGameItemModel>>($"{_apiUrl}api/home/ListUpcomingGames");

            if (result == null || result.Count == 0)
            {
                return "没有即将发售的游戏";
            }

            return JsonSerializer.Serialize(result.Select(s => new
            {
                s.Name,
                s.BriefIntroduction,
                s.PublishTime,
                id = ExtractIdFromUrl(s.Url)
            }), _jsonOptions);
        }

        private async Task<string> GetNewsAsync()
        {
            _logger.LogInformation("调用函数：{FunctionName}", "get_news");
            var result = await _httpService.GetAsync<List<HomeNewsAloneViewModel>>($"{_apiUrl}api/home/GetHomeNewsView");

            if (result == null || result.Count == 0)
            {
                return "最近没有制作组动态";
            }

            return JsonSerializer.Serialize(result.Select(s => new
            {
                s.Title,
                s.Text,
                Time = s.Time.ToString("d"),
                s.ArticleId
            }), _jsonOptions);
        }

        private async Task<string> GetEntryAsync([Description("词条id，例如：1")] int id)
        {
            _logger.LogInformation("调用函数：{FunctionName}，id={Id}", "get_entry", id);
            try
            {
                var result = await _httpService.GetAsync<EntryIndexViewModel>($"{_apiUrl}api/entries/GetEntryView/{id}?renderMarkdown=false");

                if (result == null)
                {
                    return "找不到该词条";
                }

                return JsonSerializer.Serialize(new
                {
                    result.Id,
                    result.Name,
                    result.AnotherName,
                    brief = result.BriefIntroduction,
                    result.ProductionGroups,
                    Informations = result.Information.Select(s => new
                    {
                        s.Name,
                        s.Value
                    }),
                    result.Staffs,
                    Roles = result.Roles.Select(s => new
                    {
                        s.Id,
                        s.Name,
                        brief = s.BriefIntroduction,
                        s.CV,
                        s.Birthday,
                    }),
                    StaffGames = result.StaffGames.Select(s => new
                    {
                        s.Id,
                        s.Name,
                        brief = s.BriefIntroduction,
                        s.AddInfors,
                    }),
                    entry_relevances = result.EntryRelevances.Select(s => new
                    {
                        s.Id,
                        s.Name,
                        brief = s.BriefIntroduction,
                        type = s.Type.GetDisplayName(),
                    }),
                    article_relevances = result.ArticleRelevances.Select(s => new
                    {
                        s.Id,
                        s.Name,
                        s.CreateUserName,
                        brief = s.BriefIntroduction,
                        type = s.Type.GetDisplayName(),
                    }),
                    result.Tags,
                    result.Releases
                }, _jsonOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取词条数据失败，id={Id}", id);
                return "找不到该词条";
            }
        }

        private async Task<string> GetArticleAsync([Description("词条id，例如：1")] int id)
        {
            _logger.LogInformation("调用函数：{FunctionName}，id={Id}", "get_article", id);
            try
            {
                var result = await _httpService.GetAsync<ArticleViewModel>($"{_apiUrl}api/articles/GetArticleView/{id}?renderMarkdown=false");

                if (result == null)
                {
                    return "找不到该文章";
                }

                return JsonSerializer.Serialize(new
                {
                    result.Id,
                    result.Name,
                    author = result.UserInfor?.Name,
                    result.MainPage,
                    entry_relevances = result.RelatedEntries.Select(s => new
                    {
                        s.Id,
                        s.Name,
                        brief = s.BriefIntroduction,
                        type = s.Type.GetDisplayName(),
                    }),
                    article_relevances = result.RelatedArticles.Select(s => new
                    {
                        s.Id,
                        s.Name,
                        s.CreateUserName,
                        brief = s.BriefIntroduction,
                        type = s.Type.GetDisplayName(),
                    }),
                }, _jsonOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取文章数据失败，id={Id}", id);
                return "找不到该文章";
            }
        }

        private async Task<string> SearchCnGalAsync(
            [Description("搜索的文本")] string text,
            [Description("当前的页数，默认值：1")] int current_page = 1)
        {
            _logger.LogInformation("调用函数：{FunctionName}，text={Text}，page={Page}", "search_cngal", text, current_page);
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("搜索文本不能为空", nameof(text));
            }

            var inputModel = new SearchInputModel
            {
                FilterText = text,
                CurrentPage = current_page < 1 ? 1 : current_page,
            };

            var result = await _httpService.GetAsync<SearchViewModel>($"{_apiUrl}api/home/search{inputModel.ToQueryParameterString()}");

            if (result == null || result.pagedResultDto.TotalCount == 0)
            {
                return "搜索不到结果";
            }

            var model = new SearchModel
            {
                CurrentPage = result.pagedResultDto.CurrentPage,
                TotalCount = result.pagedResultDto.TotalCount,
                TotalPage = result.pagedResultDto.TotalPages,
            };

            foreach (var item in result.pagedResultDto.Data)
            {
                if (item.entry != null)
                {
                    model.Items.Add(new SearchItemModel
                    {
                        BriefIntroduction = item.entry.BriefIntroduction,
                        Name = item.entry.Name,
                        SubType = item.entry.Type.GetDisplayName(),
                        MainType = "词条",
                        Id = item.entry.Id,
                    });
                }
                else if (item.article != null)
                {
                    model.Items.Add(new SearchItemModel
                    {
                        BriefIntroduction = item.article.BriefIntroduction,
                        Name = item.article.Name,
                        SubType = item.article.Type.GetDisplayName(),
                        MainType = "文章",
                        Id = item.article.Id,
                    });
                }
                else if (item.tag != null)
                {
                    model.Items.Add(new SearchItemModel
                    {
                        BriefIntroduction = item.tag.BriefIntroduction,
                        Name = item.tag.Name,
                        MainType = "标签",
                        Id = item.tag.Id,
                    });
                }
                else if (item.periphery != null)
                {
                    model.Items.Add(new SearchItemModel
                    {
                        BriefIntroduction = item.periphery.BriefIntroduction,
                        Name = item.periphery.Name,
                        SubType = item.periphery.Type.GetDisplayName(),
                        MainType = "周边",
                        Id = item.periphery.Id,
                    });
                }
                else if (item.video != null)
                {
                    model.Items.Add(new SearchItemModel
                    {
                        BriefIntroduction = item.video.BriefIntroduction,
                        Name = item.video.Name,
                        SubType = item.video.Type,
                        MainType = "视频",
                        Id = item.video.Id,
                    });
                }
            }

            return JsonSerializer.Serialize(model, _jsonOptions);
        }
    }
}
