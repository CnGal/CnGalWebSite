using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.Core.Models;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Home;
using CnGalWebSite.APIServer.Application.Search;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Application.SteamInfors;
using CnGalWebSite.APIServer.Application.Stores;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX; 
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.Application.Search.Dtos;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Ranks;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.DataModel.ViewModel.Votes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Caching.Memory;


using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Result = CnGalWebSite.DataModel.Model.Result;

namespace CnGalWebSite.APIServer.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/home/[action]")]
    public class HomeAPIController : ControllerBase
    {
        private static readonly SortMap<Carousel, CarouselSortField> ListCarouselsSorting =
            new SortMap<Carousel, CarouselSortField>(CarouselSortField.Id, CarouselSortField.Id)
            .Add(CarouselSortField.Id, s => s.Id)
            .Add(CarouselSortField.Priority, s => s.Priority)
            .Add(CarouselSortField.Type, s => s.Type)
            .Add(CarouselSortField.Image, s => s.Image)
            .Add(CarouselSortField.Link, s => s.Link)
            .Add(CarouselSortField.Note, s => s.Note);

        private static readonly SortMap<FriendLink, FriendLinkSortField> ListFriendLinksSorting =
            new SortMap<FriendLink, FriendLinkSortField>(FriendLinkSortField.Id, FriendLinkSortField.Id)
            .Add(FriendLinkSortField.Id, s => s.Id)
            .Add(FriendLinkSortField.Priority, s => s.Priority)
            .Add(FriendLinkSortField.Image, s => s.Image)
            .Add(FriendLinkSortField.Link, s => s.Link)
            .Add(FriendLinkSortField.Name, s => s.Name);


        private readonly EditRecordUnitOfWork _unitOfWork;
        private readonly ISearchHelper _searchHelper;
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<Tag, int> _tagRepository;
        private readonly IRepository<Comment, long> _commentRepository;
        private readonly IRepository<StoreInfo, long> _storeInfoRepository;
        private readonly IRepository<Recommend, long> _recommendRepository;
        private readonly IHomeService _homeService;
        private readonly IExamineService _examineService;
        private readonly IAppHelper _appHelper;
        private readonly IMemoryCache _memoryCache;
        private readonly IHostApplicationLifetime _applicationLifetime;
        private readonly ILogger<HomeAPIController> _logger;
        private readonly IStoreInfoService _storeInfoService;
        private readonly IRepository<Carousel, int> _carouselRepository;
        private readonly IQueryService _queryService;
        private readonly IUserService _userService;
        private readonly IAiContentService _aiContentService;
        private readonly IRepository<FriendLink, int> _friendLinkRepository;

        public HomeAPIController(EditRecordUnitOfWork unitOfWork, ISearchHelper searchHelper, IAppHelper appHelper, IRepository<Article, long> articleRepository, IHostApplicationLifetime applicationLifetime, ILogger<HomeAPIController> logger, IRepository<StoreInfo, long> storeInfoRepository,
        IRepository<Entry, int> entryRepository, IHomeService homeService, IExamineService examineService, IRepository<Examine, long> examineRepository, IStoreInfoService storeInfoService, IRepository<Tag, int> tagRepository, IRepository<Recommend, long> recommendRepository,
        IRepository<Comment, long> commentRepository, IRepository<Carousel, int> carouselRepository, IQueryService queryService, IRepository<FriendLink, int> friendLinkRepository, IUserService userService, IMemoryCache memoryCache, IAiContentService aiContentService)
        {
            _unitOfWork = unitOfWork;
            _searchHelper = searchHelper;
            _entryRepository = entryRepository;
            _homeService = homeService;
            _examineService = examineService;
            _appHelper = appHelper;
            _examineRepository = examineRepository;
            _articleRepository = articleRepository;
            _logger = logger;
            _applicationLifetime = applicationLifetime;
            _tagRepository = tagRepository;
            _commentRepository = commentRepository;
            _storeInfoService = storeInfoService;
            _storeInfoRepository = storeInfoRepository;
            _recommendRepository = recommendRepository;
            _carouselRepository = carouselRepository;
            _queryService = queryService;
            _friendLinkRepository = friendLinkRepository;
            _userService = userService;
            _memoryCache = memoryCache;
            _aiContentService = aiContentService;
        }

        /// <summary>
        /// 获取近期发售的游戏
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<PublishedGameItemModel>>> ListPublishedGames([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            return await _homeService.ListPublishedGames(aiMode);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<RecentlyDemoGameItemModel>>> ListRecentlyDemoGames([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            return await _homeService.ListRecentlyDemoGames(aiMode);
        }

        /// <summary>
        /// 获取近期编辑的游戏或制作组
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<RecentlyEditedGameItemModel>>> ListRecentlyEditedGames([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            return await _homeService.ListRecentlyEditedGames(aiMode);

        }

        /// <summary>
        /// 获取即将发售游戏
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<UpcomingGameItemModel>>> ListUpcomingGames([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            return await _homeService.ListUpcomingGames(aiMode);

        }

        /// <summary>
        /// 获取友情链接
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<FriendLinkItemModel>>> ListFriendLinks()
        {
            return await _homeService.ListFriendLinks();

        }

        /// <summary>
        /// 获取通知
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<AnnouncementItemModel>>> ListAnnouncements()
        {
            return await _homeService.ListAnnouncements();

        }

        /// <summary>
        /// 获取最近发布的文章
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<LatestArticleItemModel>>> ListLatestArticles()
        {
            return await _homeService.ListLatestArticles();

        }

        /// <summary>
        /// 获取最近发布的视频
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<LatestVideoItemModel>>> ListLatestVideos()
        {
            return await _homeService.ListLatestVideos();

        }

        /// <summary>
        /// 获取最近发布的动态
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<HomeNewsAloneViewModel>>> GetHomeNewsViewAsync()
        {
            return await _homeService.GetHomeNewsViewAsync();

        }

        /// <summary>
        /// 获取轮播图
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<CarouselViewModel>>> GetHomeCarouselsViewAsync()
        {
            try
            {
                return await _homeService.GetHomeCarouselsViewAsync();
            }
            catch
            {
                //轮播图获取失败 记录日志但不重启
                return NotFound();
            }
        }

        [AllowAnonymous, HttpGet("/api/banners/ListPublished")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<PublishedBanners> ListPublished(int page = 1)
        {
            var ranked = await _homeService.ListPublishedBannersAsync();
            var offset = (Math.Clamp(page, 1, Math.Max(1, (ranked.Count + 19) / 20)) - 1) * 20;
            return new PublishedBanners
            {
                Items = ranked.Skip(offset).Take(20).ToList(),
                Total = ranked.Count, Pinned = ranked.Count(c => c.IsPinned)
            };
        }

        /// <summary>
        /// 获取活动轮播图
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<CarouselViewModel>>> GetActivityCarouselsViewAsync()
        {
            return await _homeService.GetActivityCarouselsViewAsync();
        }

        /// <summary>
        /// 获取广告
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<CarouselViewModel>>> GetAdvertisingCarouselsViewAsync([FromQuery] bool pc)
        {
            var carouses = await _carouselRepository.GetAll().AsNoTracking().Where(s => (pc ? s.Type == CarouselType.AdvertisingPC : s.Type == CarouselType.AdvertisingApp) && s.Priority >= 0).OrderByDescending(s => s.Priority).ToListAsync();

            var model = new List<CarouselViewModel>();
            foreach (var item in carouses)
            {
                model.Add(new CarouselViewModel
                {
                    Image = _appHelper.GetImagePath(item.Image, ""),
                    Link = item.Link,
                    Note = item.Note,
                    Priority = item.Priority,
                    Type = item.Type,
                    Id = item.Id,
                });
            }

            return model;
        }

        /// <summary>
        ///
        /// </summary>
        /// <param name="Types"></param>
        /// <param name="Times">时间戳 格式 13位 xxx-xxx</param>
        /// <param name="Text"></param>
        /// <param name="sortField">排序字段</param>
        /// <param name="sortDirection">排序方向</param>
        /// <param name="Page"></param>
        /// <param name="aiMode">AI内容模式</param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<SearchViewModel>> SearchAsync([FromQuery] string[] Types, [FromQuery] string[] Times, [FromQuery] string Text, [FromQuery] SearchSortField sortField, [FromQuery] int Page, [FromQuery] SortDirection sortDirection = SortDirection.Descending, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            try
            {
                var input = SearchInputModel.Parse(Types, Times, Text, sortField, sortDirection, Page);
                input.AiMode = aiMode;
                return new SearchViewModel
                {
                    pagedResultDto = await _searchHelper.QueryAsync(input)
                };
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                _logger.LogError(ex, "获取搜索结果失败");
                return NotFound(ex.Message);
            }
        }

        /// <summary>
        /// 获取搜索提示
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<string>>> GetSearchTipListAsync()
        {
            return await _entryRepository.GetAll().Where(s => s.IsHidden != true).AsNoTracking().Select(s => s.Name).Where(s => string.IsNullOrWhiteSpace(s) == false).ToArrayAsync();
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<DocumentViewModel>>> GetDocumentsAsync()
        {

            var model = new List<DocumentViewModel>
                {
                    new DocumentViewModel
                    {
                        Icon = "mdi-information-outline ",
                        Title = "关于我们",
                        Id=99999,
                        Children = new List<DocumentViewModel>
                        {
                            new DocumentViewModel
                            {
                                Title = "概述",
                                Id = 767,
                            },
                            new DocumentViewModel
                            {
                                Title = "组织架构",
                                Id = 150,
                            },
                            new DocumentViewModel
                            {
                                Title = "隐私政策",
                                Id = 225,
                            }
                        }
                    }
                };


            //更新日志
            var articles = await _articleRepository.GetAll().AsNoTracking()
                .Where(s => s.Type == ArticleType.Notice && s.Name.Contains("更新") && s.Id != 766)
                .Select(s => new DocumentViewModel { Id = s.Id, Title = s.DisplayName.Replace("网站", "") })
                .ToListAsync();
            var tempDocument = new DocumentViewModel
            {
                Icon = "mdi-cloud-upload-outline ",
                Id = 99998,
                Title = "更新日志",
                Children = articles.OrderByDescending(s => s.Id).ToList()
            };
            tempDocument.Children.Insert(0, new DocumentViewModel
            {
                Title = "概览",
                Id = 766,
            });
            model.Add(tempDocument);


            //公告
            articles = await _articleRepository.GetAll().AsNoTracking()
              .Where(s => s.Type == ArticleType.Notice && s.Name.Contains("更新") == false && s.Name.Contains("th") == false && s.Id != 150 && s.Id != 225 && s.Id != 767 && s.Id != 766)
              .Select(s => new DocumentViewModel { Id = s.Id, Title = s.DisplayName })
              .ToListAsync();

            model.Add(new DocumentViewModel
            {
                Icon = "mdi-clipboard-check-multiple-outline ",
                Id = 99997,
                Title = "公告",
                Children = articles.OrderByDescending(s => s.Id).ToList()
            });

            //周报

            articles = await _articleRepository.GetAll().AsNoTracking()
             .Where(s => s.Type == ArticleType.News && s.Name.Contains("CnGal每周速报"))
             .Select(s => new DocumentViewModel { Id = s.Id, Title = s.Name.Replace("CnGal每周速报（", "").Replace("）", "") })
             .ToListAsync();

            model.Add(new DocumentViewModel
            {
                Icon = "mdi-newspaper-variant ",
                Id = 99996,
                Title = "CnGal每周速报",
                Children = articles.OrderByDescending(s => s.Id).ToList()
            });

            return model;
        }

        [AllowAnonymous]
        [HttpPost]
        public async Task<List<PersonalRecommendModel>> GetPersonalizedRecommendations(IEnumerable<int> ids)
        {
            var model = new List<PersonalRecommendModel>();

            //上限
            if (ids.Count() > 100)
            {
                return model;
            }

            var entryIds = await _entryRepository.GetAll().AsNoTracking()
                //.Include(s => s.Pictures)
                //.Where(s=>s.Pictures.Any())
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.Type == EntryType.Game && ids.Contains(s.Id) == false)
                .Select(s => s.Id)
                .ToListAsync();

            entryIds = entryIds.Random().Take(10).ToList();

            var entries = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.Releases)
                .Include(s => s.Pictures)
                .Include(s => s.Tags)
                .Where(s => entryIds.Contains(s.Id))
                .ToListAsync();

            //随机
            var random = new Random();

            //图墙
            if (entries.Count(s => s.Pictures.Any()) >= 5)
            {

                var imageEntries = new List<Entry>();

                foreach (var item in entries.Where(s => s.Pictures.Any()).Take(5))
                {
                    imageEntries.Add(item);
                }

                var temp = new PersonalRecommendModel
                {
                    Id = imageEntries.First().Id,
                    DisplayType = PersonalRecommendDisplayType.ImageGames
                };

                foreach (var item in imageEntries)
                {
                    entries.Remove(item);

                    temp.ImageCards.Add(new PersonalRecommendImageCardModel
                    {
                        Id = item.Id,
                        Name = item.DisplayName,
                        Image = item.Pictures.ToList().Random().OrderBy(s => s.Priority).FirstOrDefault()?.Url
                    });
                }

                model.Add(temp);
            }

            foreach (var item in entries)
            {


                var randomNum = random.Next(0, 2);
                if (/*randomNum == 0&&*/item.Pictures.Count > 3)
                {
                    var temp = new PersonalRecommendModel
                    {
                        Id = item.Id,
                        BriefIntroduction = item.BriefIntroduction,
                        DisplayType = PersonalRecommendDisplayType.Gallery,
                        MainPicture = _appHelper.GetImagePath(item.MainPicture, "app.png"),
                        Name = item.DisplayName,
                        Images = item.Pictures.Select(s => s.Url).ToList(),
                        Tags = item.Tags.Where(s => s.Name.Contains("字幕") == false && s.Name.Contains("语音") == false).Select(s => s.Name).ToList()
                    };
                    if (string.IsNullOrWhiteSpace(item.MainPicture) == false)
                    {
                        temp.Images.Insert(0, item.MainPicture);
                    }

                    model.Add(temp);

                    var release = item.Releases.FirstOrDefault(s => s.PublishPlatformType == PublishPlatformType.Steam && string.IsNullOrWhiteSpace(s.Link) == false);
                    if (release != null)
                    {
                        temp.SteamId = release.Link;
                    }
                }
                else
                {
                    //纯文本

                    var temp = new PersonalRecommendModel
                    {
                        Id = item.Id,
                        BriefIntroduction = item.BriefIntroduction,
                        DisplayType = PersonalRecommendDisplayType.PlainText,
                        MainPicture = _appHelper.GetImagePath(item.MainPicture, "app.png"),
                        Name = item.DisplayName
                    };

                    model.Add(temp);

                    var release = item.Releases.OrderBy(s => s.Time).FirstOrDefault(s => s.Time != null && s.Type == GameReleaseType.Official);

                    if (release != null)
                    {
                        var infor = new GameReleaseViewModel
                        {
                            Engine = release.Engine,
                            GamePlatformTypes = release.GamePlatformTypes,
                            Link = release.Link,
                            Name = release.Name,
                            PublishPlatformName = release.PublishPlatformName,
                            PublishPlatformType = release.PublishPlatformType,
                            Time = release.Time,
                            TimeNote = release.TimeNote,
                            Type = release.Type,
                            StoreInfor = await _storeInfoService.Get(release.PublishPlatformType, release.PublishPlatformName, release.Link, release.Name, item.Id)
                        };
                        temp.Release = infor;
                    }
                }
            }

            return model;
        }


        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<FreeGameItemModel>>> ListFreeGames([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            var aiIds = aiMode == AiContentMode.None ? new HashSet<int>() : await _aiContentService.GetAiGameIdsAsync();
            var entryIds = await _tagRepository.GetAll().AsNoTracking()
                .Include(s => s.Entries)
                .Where(s => s.Name == "免费")
                .Select(s => s.Entries.Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Id).ToList())
                .FirstOrDefaultAsync();

            entryIds = aiMode switch
            {
                AiContentMode.Hide => entryIds.Where(x => !aiIds.Contains(x)).ToList(),
                AiContentMode.Only => entryIds.Where(aiIds.Contains).ToList(),
                _ => entryIds
            };
            entryIds = entryIds.ToList().Random().Take(16).ToList();

            var entries = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.Tags)
                .Where(s => entryIds.Contains(s.Id)).ToListAsync();

            var model = new List<FreeGameItemModel>();
            foreach (var item in entries)
            {
                model.Add(new FreeGameItemModel
                {
                    Id = item.Id,
                    Image = _appHelper.GetImagePath(item.MainPicture, "app.png"),
                    Name = item.DisplayName,
                    Url = "entries/index/" + item.Id,
                    BriefIntroduction = item.BriefIntroduction,
                    Tags = item.Tags.Where(s => s.Name.Contains("字幕") == false && s.Name.Contains("语音") == false && s.Name.Contains("免费") == false && s.Name.Contains("界面") == false).Select(s => s.Name).ToList(),
                    IsAiGenerated = aiMode == AiContentMode.Mask && aiIds.Contains(item.Id)
                });
            }

            return model;
        }


        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<DiscountGameItemModel>>> ListDiscountGames([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            var aiIds = aiMode == AiContentMode.Mask
                ? await _aiContentService.GetAiGameIdsAsync()
                : null;
            var aiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                ? await _aiContentService.QueryAiGameIdsAsync()
                : null;
            var storeQuery = _storeInfoRepository.GetAll().AsNoTracking()
                .Include(s => s.Entry)
                .Where(s => s.PriceNow != null && s.CutNow != null && s.CutNow > 0 && s.Entry.IsHidden == false && string.IsNullOrWhiteSpace(s.Entry.Name) == false);
            storeQuery = aiMode switch
            {
                AiContentMode.Hide => storeQuery.Where(x => !aiGameQuery.Contains(x.Entry.Id)),
                AiContentMode.Only => storeQuery.Where(x => aiGameQuery.Contains(x.Entry.Id)),
                _ => storeQuery
            };
            var entryIds = await storeQuery.Select(s => s.Id)
                .ToListAsync();

            entryIds = entryIds.ToList().Random().Take(16).ToList();

            var games = await _storeInfoRepository.GetAll().AsNoTracking()
                .Include(s => s.Entry)
                .Where(s => entryIds.Contains(s.Id))
                .ToListAsync();

            var model = new List<DiscountGameItemModel>();
            foreach (var item in games)
            {
                var temp = new DiscountGameItemModel
                {
                    Id = item.Entry.Id,
                    Image = _appHelper.GetImagePath(item.Entry.MainPicture, "app.png"),
                    Name = item.Entry.DisplayName,
                    Url = "entries/index/" + item.Entry.Id,
                    BriefIntroduction = item.Entry.BriefIntroduction,
                    Price = item.PriceNow.Value,
                    Cut = item.CutNow.Value,
                    IsAiGenerated = aiMode == AiContentMode.Mask && aiIds.Contains(item.Entry.Id)
                };

                model.Add(temp);
            }

            return model;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<EvaluationItemModel>>> ListEvaluations()
        {
            var entryIds = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images)
                .Include(s => s.Pictures)
                .Where(s => s.Articles.Count >= 3 && s.WebsiteAddInfor != null && s.WebsiteAddInfor.Images.Any())
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                .Select(s => s.Id)
                .ToListAsync();

            entryIds = entryIds.ToList().Random().Take(6).ToList();


            var entries = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.Articles).ThenInclude(s => s.CreateUser)
                .Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images)
                .Include(s => s.Pictures)
                .Where(s => entryIds.Contains(s.Id))
                .ToListAsync();

            var model = new List<EvaluationItemModel>();

            foreach (var item in entries)
            {
                model.Add(new EvaluationItemModel
                {
                    Image = _appHelper.GetImagePath(item.Pictures.Any(s => s.Priority != 0) ? item.Pictures.OrderByDescending(s => s.Priority).First().Url : item.WebsiteAddInfor.Images.OrderByDescending(s => s.Priority).ThenBy(s => s.Type).ThenBy(s => s.Size).First().Url, "app.png"),
                    Name = item.DisplayName,
                    Url = "entries/index/" + item.Id,
                    Articles = item.Articles.OrderByDescending(s => s.Priority).ThenByDescending(s => s.Type).Take(4).Select(s => new EvaluationArticleItemModel
                    {
                        Id = s.Id,
                        Image = _appHelper.GetImagePath(s.MainPicture, "app.png"),
                        Name = s.Name,
                        OriginalAuthor = string.IsNullOrWhiteSpace(s.OriginalAuthor) ? s.CreateUser.UserName : s.OriginalAuthor,
                        Type = s.Type,
                    }).ToList()
                });
            }

            return model;
        }


        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<LatestCommentItemModel>>> ListLatestComments([FromQuery] bool renderMarkdown = true)
        {
            var comments = await _commentRepository.GetAll().AsNoTracking()
                .Include(s => s.ApplicationUser)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Text) == false)
                .OrderByDescending(s => s.CommentTime)
                .Take(6)
                .ToListAsync();

            var model = new List<LatestCommentItemModel>();

            foreach (var item in comments)
            {
                model.Add(new LatestCommentItemModel
                {
                    Url = item.EntryId != null ? $"entries/index/{item.EntryId}" : item.ArticleId != null ? $"articles/index/{item.ArticleId}" : item.Periphery != null ? $"peripheries/index/{item.PeripheryId}" : item.LotteryId != null ? $"lotteries/index/{item.LotteryId}" : item.VoteId != null ? $"votes/index/{item.VoteId}" : item.VideoId != null ? $"videos/index/{item.VideoId}" : $"space/index/{item.ApplicationUserId}",
                    UserName = item.ApplicationUser.UserName,
                    Time = item.CommentTime.ToTimeFromNowString(),
                    Content = renderMarkdown ? _appHelper.MarkdownToHtml(item.Text) : item.Text,
                    UserImage = _appHelper.GetImagePath(item.ApplicationUser.PhotoPath, "user.png"),
                    UserId = item.ApplicationUserId
                });
            }

            return model;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<HotTagItemModel>>> ListHotTags()
        {
            const string cacheKey = "HotTags_List";

            // 尝试从缓存中获取数据
            if (_memoryCache.TryGetValue(cacheKey, out List<HotTagItemModel> cachedModel))
            {
                return cachedModel;
            }

            // 如果缓存中没有数据，则执行数据库查询
            var entries = await _tagRepository.GetAll().AsNoTracking()
                .Include(s => s.Entries)
                .Where(s => s.Entries.Count >= 6)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                .Where(s => s.Name.Contains("STAFF") == false && s.Name.Contains("配音") == false && s.Name.Contains("城市群") == false && s.Name.Contains("声线") == false && s.Name.Contains("字幕") == false)
                .OrderByDescending(s => s.Priority).ThenByDescending(s => s.Entries.Count)
                .Take(15)
                .ToListAsync();

            var model = new List<HotTagItemModel>();

            foreach (var item in entries)
            {
                model.Add(new HotTagItemModel
                {
                    Name = item.Name,
                    Url = "tags/index/" + item.Id,
                });
            }

            // 将结果缓存，设置过期时间为30分钟
            var cacheOptions = new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(300),
                SlidingExpiration = TimeSpan.FromMinutes(100), // 100分钟无访问则过期
                Priority = CacheItemPriority.Normal
            };

            _memoryCache.Set(cacheKey, model, cacheOptions);

            return model;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<HotRecommendItemModel>>> ListHotRecommends([FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            var aiIds = aiMode == AiContentMode.Mask
                ? await _aiContentService.GetAiGameIdsAsync()
                : null;
            var aiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                ? await _aiContentService.QueryAiGameIdsAsync()
                : null;
            var recommendQuery = _recommendRepository.GetAll().AsNoTracking()
                .Include(s => s.Entry)
                .Where(s => s.Entry != null && s.Entry.IsHidden == false && s.IsHidden == false);
            recommendQuery = aiMode switch
            {
                AiContentMode.Hide => recommendQuery.Where(x => !aiGameQuery.Contains(x.EntryId)),
                AiContentMode.Only => recommendQuery.Where(x => aiGameQuery.Contains(x.EntryId)),
                _ => recommendQuery
            };
            var entryIds = await recommendQuery
                .Select(s => s.EntryId)
                .ToListAsync();

            entryIds = entryIds.ToList().Random().Take(16).ToList();

            var entries = await _recommendRepository.GetAll().AsNoTracking()
                .Include(s => s.Entry)
                .Where(s => entryIds.Contains(s.EntryId)).ToListAsync();

            var model = new List<HotRecommendItemModel>();
            foreach (var item in entries)
            {
                model.Add(new HotRecommendItemModel
                {
                    Id = item.EntryId,
                    Image = _appHelper.GetImagePath(item.Entry.MainPicture, "app.png"),
                    Name = item.Entry.DisplayName,
                    Url = "entries/index/" + item.EntryId,
                    BriefIntroduction = item.Entry.BriefIntroduction,
                    Reason = item.Reason,
                    IsAiGenerated = aiMode == AiContentMode.Mask && aiIds.Contains(item.EntryId)
                });
            }

            return model;
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<CarouselOverviewModel, CarouselSortField>> ListCarousels(QueryParameterModel<CarouselSortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<Carousel, CarouselSortField>(_carouselRepository.GetAll().AsSingleQuery(), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Note.Contains(model.SearchText)), ListCarouselsSorting);

            return new QueryResultModel<CarouselOverviewModel, CarouselSortField>
            {
                Items = await items.Select(s => new CarouselOverviewModel
                {
                    Id = s.Id,
                    Priority = s.Priority,
                    GameEntryId = s.GameEntryId,
                    PublishAt = s.PublishAt,
                    PinStartAt = s.PinStartAt,
                    PinEndAt = s.PinEndAt,
                    SourceExamineId = s.SourceExamineId,
                    Type = s.Type,
                    Image = s.Image,
                    Link = s.Link,
                    Note = s.Note
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<ActionResult<CarouselEditModel>> EditCarouselAsync(int id)
        {
            var item = await _carouselRepository.FirstOrDefaultAsync(s => s.Id == id);
            if (item == null)
            {
                return NotFound("无法找到目标");
            }

            var model = new CarouselEditModel
            {
                Id = item.Id,
                Priority = item.Priority,
                GameEntryId = item.GameEntryId,
                PublishAt = item.PublishAt,
                PinStartAt = item.PinStartAt,
                PinEndAt = item.PinEndAt,
                SourceExamineId = item.SourceExamineId,
                Type = item.Type,
                Image = item.Image,
                Link = item.Link,
                Note = item.Note
            };

            return model;
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<ActionResult<Result>> EditCarouselAsync(CarouselEditModel model)
        {
            return await _unitOfWork.RunAsync(async () =>
            {
                if (model.GameEntryId.HasValue) await _unitOfWork.LockAsync<Entry>(model.GameEntryId.Value);
                await _unitOfWork.LockCarouselScheduleAsync();
                return await SaveCarouselAsync(model);
            }, r => r.Successful, retryOnDeadlock: true);
        }

        private async Task<Result> SaveCarouselAsync(CarouselEditModel model)
        {
            var now = DateTime.UtcNow;
            var item = model.Id == 0 ? new Carousel()
                : await _carouselRepository.GetAll().FirstOrDefaultAsync(c => c.Id == model.Id);
            if (item == null) return new Result { Error = "项目不存在" };
            if (item.PublishAt.HasValue && model.Type != CarouselType.Home)
                return new Result { Error = "已排期的首页横幅不能更改类型。" };
            if (item.GameEntryId.HasValue && item.PublishAt <= now && model.GameEntryId != item.GameEntryId)
                return new Result { Error = "横幅上线后不能更换游戏。" };
            if (item.SourceExamineId.HasValue && (model.Type != CarouselType.Home ||
                item.GameEntryId != model.GameEntryId || item.SourceExamineId != model.SourceExamineId))
                return new Result { Error = "已审核横幅不能更改类型、关联游戏或审核记录。" };
            if (model.Type == CarouselType.Home)
            {
                if (model.Priority < -1) return new Result { Error = "首页横幅权重不能低于 -1。" };
                if (model.Priority >= 0 && model.GameEntryId is int game && !await _entryRepository.GetAll()
                    .AnyAsync(g => g.Id == game && !g.IsHidden && g.Type == EntryType.Game))
                    return new Result { Error = "请选择公开的游戏词条。" };
                if (item.PublishAt <= now && item.PublishAt != model.PublishAt)
                    return new Result { Error = "横幅已上线，不能修改上线时间。" };
                if (item.PublishAt != model.PublishAt && model.PublishAt < now)
                    return new Result { Error = "预约时间须晚于当前时间。" };
                var publishAt = model.PublishAt ?? (item.Id == 0 || item.PublishAt.HasValue ? now : (DateTime?)null);
                var schedule = new BannerSchedule { PublishAt = publishAt, PinStartAt = model.PinStartAt, PinEndAt = model.PinEndAt };
                if (item.Id == 0 && !schedule.PinStartAt.HasValue && !schedule.PinEndAt.HasValue && publishAt is DateTime start)
                {
                    if (start > HomeBannerSelection.LatestDefaultPublishUtc)
                        return new Result { Error = "预约时间超出有效范围。" };
                    schedule.PinStartAt = start;
                    schedule.PinEndAt = start.AddDays(BannerSchedule.DefaultPinDays);
                }
                if (HomeBannerSelection.ValidateSchedule(schedule) is string conflict)
                    return new Result { Error = conflict };
                if (model.GameEntryId.HasValue && await _carouselRepository.GetAll().AnyAsync(c =>
                    c.Type == CarouselType.Home && c.Id != model.Id && c.GameEntryId == model.GameEntryId && c.PublishAt == publishAt))
                    return new Result { Error = publishAt.HasValue ? "该游戏此时已有排期。" : "该游戏已关联历史横幅。" };
                item.GameEntryId = model.GameEntryId;
                item.PublishAt = publishAt;
                item.PinStartAt = schedule.PinStartAt;
                item.PinEndAt = schedule.PinEndAt;
            }
            else
            {
                item.GameEntryId = null;
                item.PublishAt = item.PinStartAt = item.PinEndAt = null;
            }

            item.Priority = model.Priority;
            item.Type = model.Type;
            item.Image = model.Image;
            item.Link = model.Link;
            item.Note = model.Note;
            if (item.Id == 0) await _carouselRepository.InsertAsync(item);
            else await _carouselRepository.UpdateAsync(item);
            return new Result { Successful = true };
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<ActionResult<Result>> EditCarouselPriorityAsync(EditEntryPriorityViewModel model)
        {
            return await _unitOfWork.RunAsync(async () =>
            {
                await _unitOfWork.LockCarouselScheduleAsync();
                var selected = await _carouselRepository.GetAll().Where(c => model.Ids.Contains(c.Id)).ToListAsync();
                foreach (var row in selected)
                {
                    row.Priority = row.Type == CarouselType.Home
                        ? (int)Math.Clamp((long)Math.Max(-1, row.Priority) + model.PlusPriority, -1, int.MaxValue)
                        : row.Priority + model.PlusPriority;
                }
                return new Result { Successful = true };
            }, r => r.Successful, retryOnDeadlock: true);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<FriendLinkOverviewModel, FriendLinkSortField>> ListFriendLinks(QueryParameterModel<FriendLinkSortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<FriendLink, FriendLinkSortField>(_friendLinkRepository.GetAll().AsSingleQuery(), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Name.Contains(model.SearchText)), ListFriendLinksSorting);

            return new QueryResultModel<FriendLinkOverviewModel, FriendLinkSortField>
            {
                Items = await items.Select(s => new FriendLinkOverviewModel
                {
                    Id = s.Id,
                    Priority = s.Priority,
                    Image = s.Image,
                    Link = s.Link,
                    Name = s.Name,
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<ActionResult<FriendLinkEditModel>> EditFriendLinkAsync(int id)
        {
            var item = await _friendLinkRepository.FirstOrDefaultAsync(s => s.Id == id);
            if (item == null)
            {
                return NotFound("无法找到目标");
            }

            var model = new FriendLinkEditModel
            {
                Id = item.Id,
                Priority = item.Priority,
                Name = item.Name,
                Image = item.Image,
                Link = item.Link,
            };

            return model;
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<ActionResult<Result>> EditFriendLinkAsync(FriendLinkEditModel model)
        {
            FriendLink item = null;
            if (model.Id == 0)
            {
                item = await _friendLinkRepository.InsertAsync(new FriendLink
                {
                    Id = model.Id,
                    Priority = model.Priority,
                    Name = model.Name,
                    Image = model.Image,
                    Link = model.Link,
                });
                model.Id = item.Id;
                _friendLinkRepository.Clear();
            }

            item = await _friendLinkRepository.GetAll().FirstOrDefaultAsync(s => s.Id == model.Id);


            if (item == null)
            {
                return new Result { Successful = false, Error = "项目不存在" };
            }

            item.Id = model.Id;
            item.Priority = model.Priority;
            item.Name = model.Name;
            item.Image = model.Image;
            item.Link = model.Link;

            await _friendLinkRepository.UpdateAsync(item);

            return new Result { Successful = true };
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<ActionResult<Result>> EditFriendLinkPriorityAsync(EditEntryPriorityViewModel model)
        {
            await _friendLinkRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(s => s.Priority, b => b.Priority + model.PlusPriority));

            return new Result { Successful = true };
        }
    }
}
