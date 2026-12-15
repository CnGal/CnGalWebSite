using CnGalWebSite.APIServer.Application.Articles;
using CnGalWebSite.APIServer.Application.Comments;
using CnGalWebSite.APIServer.Application.Disambigs;
using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Application.Favorites;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Perfections;
using CnGalWebSite.APIServer.Application.Peripheries;
using CnGalWebSite.APIServer.Application.PlayedGames;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.Tags;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Application.Videos;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.APIServer.Extentions;
using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.ExamineModel.Articles;
using CnGalWebSite.DataModel.ExamineModel.Comments;
using CnGalWebSite.DataModel.ExamineModel.Dismbigs;
using CnGalWebSite.DataModel.ExamineModel.Entries;
using CnGalWebSite.DataModel.ExamineModel.FavoriteFolders;
using CnGalWebSite.DataModel.ExamineModel.Peripheries;
using CnGalWebSite.DataModel.ExamineModel.PlayedGames;
using CnGalWebSite.DataModel.ExamineModel.Shared;
using CnGalWebSite.DataModel.ExamineModel.Tags;
using CnGalWebSite.DataModel.ExamineModel.Users;
using CnGalWebSite.DataModel.ExamineModel.Videos;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Disambig;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.Helper.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Message = CnGalWebSite.DataModel.Model.Message;
using Tag = CnGalWebSite.DataModel.Model.Tag;

namespace CnGalWebSite.APIServer.Application.Examines
{
    public class ExamineService : IExamineService
    {
        private static readonly CnGalWebSite.Core.Services.Query.SortMap<Examine, ExamineSortField> ListSorting =
            new CnGalWebSite.Core.Services.Query.SortMap<Examine, ExamineSortField>(ExamineSortField.Id, ExamineSortField.Id)
            .Add(ExamineSortField.Id, s => s.Id)
            .Add(ExamineSortField.Operation, s => s.Operation)
            .Add(ExamineSortField.IsPassed, s => s.IsPassed)
            .Add(ExamineSortField.PassedTime, s => s.PassedTime)
            .Add(ExamineSortField.ApplyTime, s => s.ApplyTime)
            .Add(ExamineSortField.Comments, s => s.Comments)
            .Add(ExamineSortField.ApplicationUserId, s => s.ApplicationUserId)
            .Add(ExamineSortField.UserName, s => s.ApplicationUser.UserName)
            .Add(ExamineSortField.PassedAdminName, s => s.PassedAdminName);

        private readonly IRepository<Examine, int> _examineRepository;
        private readonly IAppHelper _appHelper;
        private readonly CnGalWebSite.APIServer.Infrastructure.AppDbContext _dbContext;
        private readonly RecordHistoryService _history;
        private readonly IRepository<Disambig, int> _disambigRepository;
        private readonly IRepository<Tag, int> _tagRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Comment, long> _commentRepository;
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Periphery, long> _peripheryRepository;
        private readonly IRepository<ApplicationUser, string> _userRepository;
        private readonly IRepository<PlayedGame, long> _playedGameRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IRepository<FavoriteFolder, long> _favoriteFolderRepository;
        private readonly IEntryService _entryService;
        private readonly IPeripheryService _peripheryService;
        private readonly IArticleService _articleService;
        private readonly ITagService _tagService;
        private readonly IDisambigService _disambigService;
        private readonly IUserService _userService;
        private readonly IRankService _rankService;
        private readonly IVideoService _videoService;
        private readonly IPerfectionService _perfectionService;
        private readonly IPlayedGameService _playedGameService;
        private readonly IFavoriteFolderService _favoriteFolderService;
        private readonly ICommentService _commentService;
        private readonly IOptions<AutomationUsersOptions> _automationUsersOptions;
        
        private readonly ILogger<ExamineService> _logger;
        private readonly IRepository<Message, long> _messageRepository;
        private readonly IRepository<Vote, long> _voteRepository;
        private readonly IRepository<Lottery, long> _lotteryRepository;
        private readonly IRepository<UserCertification, long> _userCertificationRepository;
        private readonly IRepository<UserMonitor, long> _userMonitorRepository;
        private readonly IRepository<UserReviewEditRecord, long> _userReviewEditRecordRepository;


        public ExamineService(IRepository<Examine, int> examineRepository, IAppHelper appHelper, IRepository<Entry, int> entryRepository, IRankService rankService, IPerfectionService perfectionService, IRepository<FavoriteFolder, long> favoriteFolderRepository,
        IRepository<UserMonitor, long> userMonitorRepository, IRepository<UserReviewEditRecord, long> userReviewEditRecordRepository, IVideoService videoService, IRepository<Video, long> videoRepository, IFavoriteFolderService favoriteFolderService,
        IArticleService articleService, ITagService tagService, IDisambigService disambigService, IUserService userService, IRepository<ApplicationUser, string> userRepository, IRepository<Message, long> messageRepository,
        IRepository<Article, long> articleRepository, IRepository<Tag, int> tagRepository, IEntryService entryService, IPeripheryService peripheryService, IPlayedGameService playedGameService, IRepository<UserCertification, long> userCertificationRepository,
        IRepository<Comment, long> commentRepository, IRepository<Disambig, int> disambigRepository, IRepository<Periphery, long> peripheryRepository, ILogger<ExamineService> logger, IRepository<Lottery, long> lotteryRepository,
        IOptions<AutomationUsersOptions> automationUsersOptions,  IRepository<PlayedGame, long> playedGameRepository, ICommentService commentService, IRepository<Vote, long> voteRepository, CnGalWebSite.APIServer.Infrastructure.AppDbContext dbContext, RecordHistoryService history)
        {
            _examineRepository = examineRepository;
            _appHelper = appHelper;
            _articleRepository = articleRepository;
            _tagRepository = tagRepository;
            _commentRepository = commentRepository;
            _disambigRepository = disambigRepository;
            _entryRepository = entryRepository;
            _entryService = entryService;
            _articleService = articleService;
            _tagService = tagService;
            _disambigService = disambigService;
            _userService = userService;
            _userRepository = userRepository;
            _rankService = rankService;
            _perfectionService = perfectionService;
            _peripheryRepository = peripheryRepository;
            _peripheryService = peripheryService;
            _automationUsersOptions = automationUsersOptions;
            
            _logger = logger;
            _playedGameService = playedGameService;
            _playedGameRepository = playedGameRepository;
            _messageRepository = messageRepository;
            _commentService = commentService;
            _dbContext = dbContext;
            _history = history;
            _lotteryRepository = lotteryRepository;
            _voteRepository = voteRepository;
            _userCertificationRepository = userCertificationRepository;
            _userMonitorRepository = userMonitorRepository;
            _userReviewEditRecordRepository = userReviewEditRecordRepository;
            _videoService = videoService;
            _videoRepository = videoRepository;
            _favoriteFolderRepository = favoriteFolderRepository;
            _favoriteFolderService = favoriteFolderService;
        }

        public async Task<PagedResultDto<ExaminedNormalListModel>> GetPaginatedResult(GetExamineInput input, int entryId = 0, string userId = "")
        {
            var query = entryId > 0
                ? _examineRepository.GetAll().AsNoTracking().Where(s => s.EntryId == entryId && s.IsPassed == true)
                : string.IsNullOrWhiteSpace(userId) == false
                    ? _examineRepository.GetAll().AsNoTracking().Where(s => s.ApplicationUserId == userId)
                    : _examineRepository.GetAll().AsNoTracking();

            //判断是否是条件筛选
            if (!string.IsNullOrWhiteSpace(input.ScreeningConditions))
            {
                switch (input.ScreeningConditions)
                {
                    case "Passing":
                        query = query.Where(s => s.IsPassed == null);
                        break;
                    case "Passed":
                        query = query.Where(s => s.IsPassed == true);
                        break;
                    case "UnPassed":
                        query = query.Where(s => s.IsPassed == false);
                        break;

                }
            }
            //判断输入的查询名称是否为空
            if (!string.IsNullOrWhiteSpace(input.FilterText))
            {
                //尝试将查询翻译成操作
                var operation = Operation.None;
                switch (input.FilterText)
                {
                    case "修改用户主页":
                        operation = Operation.UserMainPage;
                        break;
                    case "编辑词条主要信息":
                        operation = Operation.EstablishMain;
                        break;
                    case "编辑词条附加信息":
                        operation = Operation.EstablishAddInfor;
                        break;
                    case "编辑词条主页":
                        operation = Operation.EstablishMainPage;
                        break;
                    case "编辑词条图片":
                        operation = Operation.EstablishImages;
                        break;
                    case "编辑词条相关链接":
                        operation = Operation.EstablishRelevances;
                        break;
                    case "编辑词条标签":
                        operation = Operation.EstablishTags;
                        break;
                    case "编辑文章主要信息":
                        operation = Operation.EditArticleMain;
                        break;
                    case "编辑文章关联词条":
                        operation = Operation.EditArticleRelevanes;
                        break;
                    case "编辑文章内容":
                        operation = Operation.EditArticleMainPage;
                        break;
                }
                query = query.Where(s => s.ApplicationUser.UserName.Contains(input.FilterText)
                  || s.Context.Contains(input.FilterText)
                  || (s.Entry != null && s.Entry.Name.Contains(input.FilterText))
                  || (s.Article != null && s.Article.Name.Contains(input.FilterText))
                  || s.Operation == operation);
            }
            //统计查询数据的总条数
            var count = query.Count();
            //根据需求进行排序，然后进行分页逻辑的计算
            query = input.IsVisual
                ? ListSorting.Apply(query, input.Sorts).Skip(input.CurrentPage).Take(input.MaxResultCount)
                : ListSorting.Apply(query, input.Sorts).Skip((input.CurrentPage - 1) * input.MaxResultCount).Take(input.MaxResultCount);

            //将结果转换为List集合 加载到内存中
            var models = count != 0 ? await GetExaminesToNormalListAsync(query, false) : new List<ExaminedNormalListModel>();
            var dtos = new PagedResultDto<ExaminedNormalListModel>
            {
                TotalCount = count,
                CurrentPage = input.CurrentPage,
                MaxResultCount = input.MaxResultCount,
                Data = models,
                FilterText = input.FilterText,

                ScreeningConditions = input.ScreeningConditions
            };
            return dtos;
        }


        public async Task<bool> GetExamineView(ExamineViewModel model, Examine examine, bool includeHistory = true)
        {
            using var read = new RecordReadScope(_dbContext);
            model.RawContent = null;
            model.RawBeforeContent = null;
            var success = examine.Operation switch
            {
                Operation.UserMainPage => GetUserMainPageExamineView(model, examine),
                Operation.EditUserMain => await GetEditUserMainExamineView(model, examine),
                Operation.EstablishMain => await GetEstablishMainExamineView(model, examine),
                Operation.EstablishAddInfor => await GetEstablishAddInforExamineView(model, examine),
                Operation.EstablishImages => await GetEstablishImagesExamineView(model, examine),
                Operation.EstablishRelevances => await GetEstablishRelevancesExamineView(model, examine),
                Operation.EstablishTags => await GetEstablishTagsExamineView(model, examine),
                Operation.EstablishMainPage => await GetEstablishMainPageExamineView(model, examine),
                Operation.EditArticleMain => await GetEditArticleMainExamineView(model, examine),
                Operation.EditArticleRelevanes => await GetEditArticleRelevanesExamineView(model, examine),
                Operation.EditArticleMainPage => await GetEditArticleMainPageExamineView(model, examine),
                Operation.PubulishComment => await GetPubulishCommentExamineView(model, examine),
                Operation.DisambigMain => await GetDisambigMainExamineView(model, examine),
                Operation.DisambigRelevances => await GetDisambigRelevancesExamineView(model, examine),
                Operation.EditPeripheryMain => await GetEditPeripheryMainExamineView(model, examine),
                Operation.EditPeripheryImages => await GetEditPeripheryImagesExamineView(model, examine),
                Operation.EditPeripheryRelatedEntries => await GetEditPeripheryRelatedEntriesExamineView(model, examine),
                Operation.EditPeripheryRelatedPeripheries => await GetEditPeripheryRelatedPeripheriesExamineView(model, examine),
                Operation.EditTagMain => await GetEditTagMainExamineView(model, examine),
                Operation.EditTagChildTags => await GetEditTagChildTagsExamineView(model, examine),
                Operation.EditTagChildEntries => await GetEditTagChildEntriesExamineView(model, examine),
                Operation.EditPlayedGameMain => await GetEditPlayedGameMainExamineView(model, examine),
                Operation.EstablishAudio => await GetEstablishAudioExamineView(model, examine),
                Operation.RequestUserCertification => await GetEditUserCertificationMainExamineView(model, examine),
                Operation.EditVideoMain => await GetEditVideoMainExamineView(model, examine),
                Operation.EditVideoRelevanes => await GetEditVideoRelevanesExamineView(model, examine),
                Operation.EditVideoMainPage => await GetEditVideoMainPageExamineView(model, examine),
                Operation.EditVideoImages => await GetEditVideoImagesExamineView(model, examine),
                Operation.EditFavoriteFolderMain => await GetEditFavoriteFolderMainExamineView(model, examine),
                Operation.EstablishWebsite => await GetEstablishWebsiteExamineView(model, examine),
                _ => false,
            };
            if (includeHistory && success && examine.IsPassed == true && RecordHistoryService.Supports(examine))
            {
                // 历史不可用时保持各分项的兜底展示，而不是让整页失败。
                var frame = await _history.GetFrameAsync(examine);
                if (frame is not null)
                {
                    model.BeforeModel = frame.Before;
                    model.AfterModel = frame.After;
                    if (examine.Operation is Operation.EstablishMainPage or Operation.EditArticleMainPage or Operation.EditVideoMainPage)
                    {
                        model.RawBeforeContent = frame.BeforeMainPage ?? "";
                        // 原始数据页签展示作者提交的 Markdown 差异，而不是渲染后 HTML 的差异。
                        model.EditOverview = new HtmlDiff.HtmlDiff(frame.BeforeMainPage ?? "", frame.AfterMainPage ?? "")
                            .Build().Replace("\r\n", "<br>");
                    }
                }
            }
            if (success)
            {
                // 源码独立传输，前端只能按文本显示；EditOverview 保留旧客户端所需的安全 HTML。
                model.RawContent = examine.Context ?? "";
                model.EditOverview = HtmlSanitizerHelper.Sanitize(model.EditOverview);
                if (model.BeforeModel != null)
                    model.BeforeModel.MainPage = HtmlSanitizerHelper.Sanitize(model.BeforeModel.MainPage);
                if (model.AfterModel != null)
                    model.AfterModel.MainPage = HtmlSanitizerHelper.Sanitize(model.AfterModel.MainPage);
            }
            return success;
        }

        public async Task<List<ExaminedNormalListModel>> GetExaminesToNormalListAsync(IQueryable<Examine> examines, bool isShowRanks)
        {
            var temp = await examines.AsNoTracking()
                          .Include(s => s.ApplicationUser)
                          .Include(s => s.Entry)
                          .Include(s => s.Tag)
                          .Include(s => s.Article)
                          .Include(s => s.Periphery)
                          .Include(s => s.Video)
                          .Select(n => new
                          {
                              n.Id,
                              n.ApplyTime,
                              n.ApplicationUser.PhotoPath,
                              n.PassedTime,
                              n.EntryId,
                              n.ArticleId,
                              n.TagId,
                              n.CommentId,
                              n.DisambigId,
                              n.PeripheryId,
                              n.PlayedGameId,
                              n.FavoriteFolderId,
                              n.VideoId,
                              TagName = n.Tag == null ? "" : n.Tag.Name,
                              EntryName = n.Entry == null ? "" : n.Entry.Name,
                              ArticleName = n.Article == null ? "" : n.Article.Name,
                              DisambigName = n.Disambig == null ? "" : n.Disambig.Name,
                              PeripheryName = n.Periphery == null ? "" : n.Periphery.Name,
                              VideoName = n.Video == null ? "" : n.Video.Name,
                              FavoriteFolderName = n.FavoriteFolder == null ? "" : n.FavoriteFolder.Name,
                              UserId = n.ApplicationUserId,
                              n.ApplicationUser.UserName,
                              n.Operation,
                              n.IsPassed,
                          })
                          .ToListAsync();
            var result = new List<ExaminedNormalListModel>();
            foreach (var item in temp)
            {
                var tempModel = new ExaminedNormalListModel
                {
                    Id = item.Id,
                    ApplyTime = item.ApplyTime,
                    PassedTime = item.PassedTime,
                    UserInfor = new UserInforViewModel {
                        Id = item.UserId,
                        Name = item.UserName,
                        PhotoPath = _appHelper.GetImagePath(item.PhotoPath, "user.png"),
                        Ranks = isShowRanks ? (await _rankService.GetUserRanks(item.UserId)).Where(s => s.Name != "编辑者").ToList() : new List<DataModel.ViewModel.Ranks.RankViewModel>(),

                    },
                    Operation = item.Operation,
                    IsPassed = item.IsPassed,
                    RelatedId = item.EntryId != null ? item.EntryId.ToString() : item.ArticleId != null ? item.ArticleId.ToString() : item.TagId != null ? item.TagId.ToString() : item.CommentId != null ? item.CommentId.ToString() : item.DisambigId != null ? item.DisambigId.ToString() : item.PeripheryId != null ? item.PeripheryId.ToString() : item.PlayedGameId != null ? item.PlayedGameId.ToString() : item.VideoId != null ? item.VideoId.ToString() : item.FavoriteFolderId != null ? item.FavoriteFolderId.ToString() : item.UserId,
                    Type = item.EntryId != null ? ExaminedNormalListModelType.Entry : item.ArticleId != null ? ExaminedNormalListModelType.Article : item.TagId != null ? ExaminedNormalListModelType.Tag : item.CommentId != null ? ExaminedNormalListModelType.Comment : item.DisambigId != null ? ExaminedNormalListModelType.Disambig : item.PeripheryId != null ? ExaminedNormalListModelType.Periphery : item.PlayedGameId != null ? ExaminedNormalListModelType.PlayedGame : item.VideoId != null ? ExaminedNormalListModelType.Video : item.FavoriteFolderId != null ? ExaminedNormalListModelType.FavoriteFolder : ExaminedNormalListModelType.User,
                    RelatedName = item.EntryId != null ? item.EntryName : item.ArticleId != null ? item.ArticleName : item.TagId != null ? item.TagName : item.DisambigId != null ? item.DisambigName : item.PeripheryId != null ? item.PeripheryName : item.CommentId != null ? "" : item.PlayedGameId != null ? "" : item.VideoId != null ? item.VideoName : item.FavoriteFolderId != null ? item.FavoriteFolderName : item.UserName
                };
                result.Add(tempModel);
            }

            return result;
        }

        public async Task<List<UserPendingDataModel>> GetUserPendingData(string Id)
        {
            var examines = await _examineRepository.GetAll().AsNoTracking()
                .Where(s => s.ApplicationUserId ==Id && s.PassedTime == null)
                .ToListAsync();



            var model = new List<UserPendingDataModel>();
            var entries = new List<Entry>();
            var articles = new List<Article>();
            var videos = new List<Video>();
            var tags = new List<Tag>();
            var peripheries = new List<Periphery>();
            var comments = new List<Comment>();
            var playedgames = new List<PlayedGame>();
            var favoriteFolders = new List<FavoriteFolder>();

            foreach (var item in examines)
            {
                if (item.EntryId!=null&& item.EntryId != 0)
                {
                    var infor = entries.FirstOrDefault(s => s.Id == item.EntryId);
                    if (infor == null)
                    {
                        infor = await _entryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == item.EntryId.Value);
                        entries.Add(infor);
                    }
                    await _entryService.UpdateEntryDataAsync(infor, item);
                   

                }
                else if (item.ArticleId != null && item.ArticleId != 0)
                {
                    var infor = articles.FirstOrDefault(s => s.Id == item.ArticleId);
                    if(infor==null)
                    {
                        infor = await _articleRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == item.ArticleId.Value);
                        articles.Add(infor);
                    }
            
                    await _articleService.UpdateArticleData(infor, item);
                   
                }
                else if (item.VideoId != null && item.VideoId != 0)
                {
                    var infor = videos.FirstOrDefault(s => s.Id == item.VideoId);
                    if(infor==null)
                    {
                        infor = await _videoRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == item.VideoId.Value);
                        videos.Add(infor);
                    }
                   
                    await _videoService.UpdateData(infor, item);
                  
                }
                else if (item.TagId != null && item.TagId != 0)
                {
                    var infor = tags.FirstOrDefault(s => s.Id == item.TagId);
                    if(infor==null)
                    {
                        infor = await _tagRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == item.TagId.Value);
                        tags.Add(infor);
                    }
                   
                    await _tagService.UpdateTagDataAsync(infor, item);
                  
                }
                else if (item.PeripheryId != null && item.PeripheryId != 0)
                {
                    var infor = peripheries.FirstOrDefault(s => s.Id == item.PeripheryId);
                    if(infor==null)
                    {
                        infor = await _peripheryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == item.PeripheryId.Value);
                        peripheries.Add(infor);
                    }
                   
                    await _peripheryService.UpdatePeripheryDataAsync(infor, item);
                  
                }
                else if (item.Operation == Operation.EditPlayedGameMain)
                {
                    var infor = playedgames.FirstOrDefault(s => s.Id == item.PlayedGameId);
                    if(infor==null)
                    {
                        infor = await _playedGameRepository.GetAll().AsNoTracking().Include(s => s.Entry).FirstOrDefaultAsync(s => s.Id == item.PlayedGameId.Value);
                        playedgames.Add(infor);
                    }
                  

                    _playedGameService.UpdatePlayedGameData(infor, item);                
                }
                else if (item.Operation == Operation.EditFavoriteFolderMain)
                {
                    var infor = favoriteFolders.FirstOrDefault(s => s.Id == item.FavoriteFolderId);
                    if (infor == null)
                    {
                        infor = await _favoriteFolderRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == item.FavoriteFolderId.Value);
                        favoriteFolders.Add(infor);
                    }


                    _favoriteFolderService.UpdateData(infor, item);
                }
                else if (item.Operation == Operation.PubulishComment)
                {
                    var infor = comments.FirstOrDefault(s => s.Id == item.CommentId);
                    if(infor==null)
                    {
                        infor= await _commentRepository.GetAll().AsNoTracking()
                        .Include(s => s.Entry)
                        .Include(s=>s.Periphery)
                        .Include(s=>s.Article)
                        .Include(s=>s.Lottery)
                        .Include(s => s.Video)
                        .Include(s=>s.ParentCodeNavigation)
                        .FirstOrDefaultAsync(s => s.Id == item.CommentId.Value);

                        comments.Add(infor);
                    }
                  

                    await _commentService.UpdateCommentDataAsync(infor, item);

                   
                }
            }


            foreach (var infor in entries)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.BriefIntroduction,
                    DisplayMode = (infor.Type == EntryType.Game || infor.Type == EntryType.ProductionGroup) ? UserPendingDataDisplayMode.Main : UserPendingDataDisplayMode.Thum,
                    MainPicture = _appHelper.GetImagePath(infor.MainPicture, (infor.Type == EntryType.Game || infor.Type == EntryType.ProductionGroup) ? "app.png" : "user.png"),
                    Name = infor.Name,
                    Thumbnail = _appHelper.GetImagePath(infor.Thumbnail, (infor.Type == EntryType.Game || infor.Type == EntryType.ProductionGroup) ? "app.png" : "user.png"),
                    Type = ExaminedNormalListModelType.Entry
                });
            }
            foreach (var infor in articles)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.BriefIntroduction,
                    DisplayMode = UserPendingDataDisplayMode.Main,
                    MainPicture = _appHelper.GetImagePath(infor.MainPicture, "certificate.png"),
                    Name = infor.Name,
                    Type = ExaminedNormalListModelType.Article
                });
            }

            foreach (var infor in videos)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.BriefIntroduction,
                    DisplayMode = UserPendingDataDisplayMode.Main,
                    MainPicture = _appHelper.GetImagePath(infor.MainPicture, "app.png"),
                    Name = infor.Name,
                    Type = ExaminedNormalListModelType.Video
                });
            }

            foreach (var infor in tags)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.BriefIntroduction,
                    DisplayMode = UserPendingDataDisplayMode.Main,
                    MainPicture = _appHelper.GetImagePath(infor.MainPicture, "app.png"),
                    Name = infor.Name,
                    Type = ExaminedNormalListModelType.Tag
                });
            }

            foreach (var infor in peripheries)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.BriefIntroduction,
                    DisplayMode = UserPendingDataDisplayMode.Main,
                    MainPicture = _appHelper.GetImagePath(infor.MainPicture, "app.png"),
                    Name = infor.Name,
                    Type = ExaminedNormalListModelType.Periphery
                });
            }

            foreach (var infor in playedgames)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.PlayImpressions,
                    Link = "/entries/index/" + infor.EntryId,
                    DisplayMode = UserPendingDataDisplayMode.Text,
                    MainPicture = _appHelper.GetImagePath(infor.Entry?.MainPicture, "app.png"),
                    Name = $"『{infor.Entry?.Name}』游玩记录",
                    Type = ExaminedNormalListModelType.PlayedGame
                });
            }

            foreach (var infor in favoriteFolders)
            {
                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    BriefIntroduction = infor.BriefIntroduction,
                    Link = "/favoritefolders/index/" + infor.Id,
                    DisplayMode = UserPendingDataDisplayMode.Main,
                    MainPicture = _appHelper.GetImagePath(infor.MainImage, "app.png"),
                    Name =infor.Name,
                    Type = ExaminedNormalListModelType.FavoriteFolder
                });
            }


            foreach (var infor in comments)
            {
                var name = "";
                var image = "";
                var link = "";

                switch (infor.Type)
                {
                    case CommentType.CommentEntries:
                        name = infor.Entry?.Name;
                        image = infor.Entry?.MainPicture;
                        link = "/entries/index/" + infor.EntryId;
                        break;
                    case CommentType.CommentArticle:
                        name = infor.Article?.Name;
                        image = infor.Article?.MainPicture;
                        link = "/artice/index/" + infor.ArticleId;
                        break;
                    case CommentType.CommentVideo:
                        name = infor.Video?.Name;
                        image = infor.Video?.MainPicture;
                        link = "/videos/index/" + infor.VideoId;
                        break;
                    case CommentType.CommentPeriphery:
                        name = infor.Periphery?.Name;
                        image = infor.Periphery?.MainPicture;
                        link = "/peripheries/index/" + infor.PeripheryId;
                        break;
                    case CommentType.CommentLottery:
                        name = infor.Lottery?.Name;
                        image = infor.Lottery?.MainPicture;
                        link = "/lotteies/index/" + infor.LotteryId;
                        break;
                    case CommentType.ReplyComment:
                        name = infor.ParentCodeNavigation?.Text.Abbreviate(10);

                        if (infor.EntryId != null)
                        {
                            image = infor.Entry?.MainPicture;
                            link = "/entries/index/" + infor.EntryId;
                        }
                        else if (infor.ArticleId != null)
                        {
                            image = infor.Article?.MainPicture;
                            link = "/artices/index/" + infor.ArticleId;
                        }
                        else if (infor.PeripheryId != null)
                        {
                            image = infor.Periphery?.MainPicture;
                            link = "/peripheries/index/" + infor.PeripheryId;
                        }
                        else if (infor.LotteryId != null)
                        {
                            image = infor.Lottery?.MainPicture;
                            link = "/lotteies/index/" + infor.LotteryId;
                        }
                        else if (infor.VideoId != null)
                        {
                            image = infor.Video?.MainPicture;
                            link = "/videos/index/" + infor.VideoId;
                        }
                        break;
                }

                model.Add(new UserPendingDataModel
                {
                    Id = infor.Id.ToString(),
                    Link = link,
                    BriefIntroduction = _appHelper.MarkdownToHtml(infor.Text),
                    DisplayMode = UserPendingDataDisplayMode.Text,
                    MainPicture = _appHelper.GetImagePath(image, "app.png"),
                    Name = string.IsNullOrWhiteSpace(name) ? "回复评论" : $"评论『{name}』",
                    Type = ExaminedNormalListModelType.Comment
                });
            }

            return model;
        }

        #region 获取审核记录视图

        #region 词条

        private static bool IsCreatingTarget(Examine examine, string name) =>
            examine.IsPassed != true && string.IsNullOrWhiteSpace(name);

        private ExaminePreDataModel InitExamineViewEntryMain(Entry entry)
        {
            var model = new ExaminePreDataModel();

            if (string.IsNullOrWhiteSpace(entry.MainPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "主图",
                    Url = _appHelper.GetImagePath(entry.MainPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(entry.Thumbnail) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "缩略图",
                    Url = _appHelper.GetImagePath(entry.Thumbnail, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(entry.BackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "大背景图",
                    Url = _appHelper.GetImagePath(entry.BackgroundPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(entry.SmallBackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "小背景图",
                    Url = _appHelper.GetImagePath(entry.SmallBackgroundPicture, "app.png"),
                });
            }

            var texts = new List<KeyValueModel>();

            if (string.IsNullOrWhiteSpace(entry.Name) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "唯一名称",
                    DisplayValue = entry.Name,
                });
            }
            if (string.IsNullOrWhiteSpace(entry.DisplayName) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "显示名称",
                    DisplayValue = entry.DisplayName,
                });
            }
            if (string.IsNullOrWhiteSpace(entry.AnotherName) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "别称",
                    DisplayValue = entry.AnotherName,
                });
            }
            if (string.IsNullOrWhiteSpace(entry.BriefIntroduction) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "简介",
                    DisplayValue = entry.BriefIntroduction,
                });
            }
            texts.Add(new KeyValueModel
            {
                DisplayName = "类型",
                DisplayValue = entry.Type.GetDisplayName(),
            });
            texts.Add(new KeyValueModel
            {
                DisplayName = "样式模板",
                DisplayValue = entry.Template.GetDisplayName(),
            });

            model.Texts.Add(new InformationsModel
            {
                Modifier = "主要信息",
                Informations = texts
            });

            return model;
        }

        public async Task<bool> GetEstablishMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }

            var entryMainBefore = IsCreatingTarget(examine, entry.Name)
                ? new ExaminePreDataModel()
                : InitExamineViewEntryMain(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            //序列化数据
            var entryMain = InitExamineViewEntryMain(entry);
            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = entryMain;
                model.AfterModel = entryMainBefore;
            }
            else
            {
                model.AfterModel = entryMain;
                model.BeforeModel = entryMainBefore;
            }
            return true;
        }

        private static ExaminePreDataModel InitExamineViewEntryAddinfor(Entry entry)
        {
            var model = new ExaminePreDataModel();
            //当前词条的视图模型
            var information = new List<InformationsModel>();
            foreach (var item in entry.Information)
            {
                var isAdd = false;
                //如果信息值为空 则不显示
                if (string.IsNullOrWhiteSpace(item.DisplayValue) == true)
                {
                    continue;
                }
                //遍历信息列表寻找关键词
                foreach (var infor in information)
                {
                    if (infor.Modifier == item.Modifier)
                    {
                        //关键词相同则添加
                        infor.Informations.Add(new KeyValueModel
                        {
                            DisplayName = item.DisplayName,
                            DisplayValue = item.DisplayValue
                        });
                        isAdd = true;
                        break;
                    }
                }
                if (isAdd == false)
                {
                    //没有找到关键词 则新建关键词
                    var temp = new InformationsModel
                    {
                        Modifier = item.Modifier,
                        Informations = new List<KeyValueModel>()
                    };
                    temp.Informations.Add(new KeyValueModel
                    {
                        DisplayName = item.DisplayName,
                        DisplayValue = item.DisplayValue
                    });
                    information.Add(temp);
                }
            }

            if(entry.EntryStaffFromEntryNavigation.Any())
            {
                var temp = new List<KeyValueModel>();
                foreach(var item in entry.EntryStaffFromEntryNavigation)
                {
                    temp.Add(new KeyValueModel
                    {
                        DisplayName = item.PositionOfficial,
                        DisplayValue = string.IsNullOrWhiteSpace(item.CustomName) ? item.ToEntryNavigation?.Name ?? item.Name : item.CustomName
                    });
                }
                information.Add(new InformationsModel
                {
                    Modifier = "STAFF",
                    Informations = temp
                });
                
            }

            if (entry.Releases.Any())
            {

                foreach (var item in entry.Releases)
                {
                    var temp = new List<KeyValueModel>();

                    if (string.IsNullOrWhiteSpace(item.Name) == false)
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "名称",
                            DisplayValue = item.Name
                        });
                    }
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "发行平台类型",
                            DisplayValue = item.PublishPlatformType.GetDisplayName()
                        });
                    temp.Add(new KeyValueModel
                    {
                        DisplayName = "类别",
                        DisplayValue = item.Type.GetDisplayName()
                    });
                    if (string.IsNullOrWhiteSpace(item.PublishPlatformName) == false)
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "发行平台名称",
                            DisplayValue = item.PublishPlatformName
                        });
                    }
                    if (item.GamePlatformTypes.Any())
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "游戏平台",
                            DisplayValue =string.Join("、", item.GamePlatformTypes.Select(s=>s.GetDisplayName()))
                        });
                    }
                    if (string.IsNullOrWhiteSpace(item.TimeNote) == false)
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "发行时间备注",
                            DisplayValue = item.TimeNote
                        });
                    }
                    if (item.Time!=null)
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "发行时间",
                            DisplayValue = item.Time.Value.ToString("yyyy年M月d日")
                        });
                    }
                    if (string.IsNullOrWhiteSpace(item.Engine) == false)
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "引擎",
                            DisplayValue = item.Engine
                        });
                    }
                    if (string.IsNullOrWhiteSpace(item.Link) == false)
                    {
                        temp.Add(new KeyValueModel
                        {
                            DisplayName = "平台Id/链接",
                            DisplayValue = item.Link
                        });
                    }
                    information.Add(new InformationsModel
                    {
                        Modifier = "发行版本 - " + (item.PublishPlatformType == PublishPlatformType.Other && string.IsNullOrWhiteSpace(item.PublishPlatformName) == false ? item.PublishPlatformName : item.PublishPlatformType.GetDisplayName()),
                        Informations = temp
                    });
                }
            }

            if (entry.Booking != null && (entry.Booking.Open || entry.Booking.Goals.Any() || entry.Booking.IsNeedNotification || entry.Booking.LotteryId != 0))
            {
                var texts = new List<KeyValueModel>
                {
                    new KeyValueModel
                    {
                        DisplayName = "开启预约",
                        DisplayValue = entry.Booking.Open ? "是" : "否",
                    },
                    new KeyValueModel
                    {
                        DisplayName = "上线后通知用户",
                        DisplayValue = entry.Booking.Open ? "是" : "否",
                    }
                };

                if(entry.Booking.LotteryId>0)
                {
                    texts.Add(new KeyValueModel
                    {
                        DisplayName = "关联抽奖",
                        DisplayValue = entry.Booking.LotteryId.ToString(),
                    });
                }
                foreach (var item in entry.Booking.Goals)
                {
                    texts.Add(new KeyValueModel
                    {
                        DisplayName = item.Name,
                        DisplayValue = item.Target.ToString(),
                    });
                }

                information.Add(new InformationsModel
                {
                    Modifier = "游戏预约",
                    Informations = texts
                });

            }
          
            model.Texts = information;

            return model;
        }

        public async Task<bool> GetEstablishAddInforExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;

            var entry = await _entryRepository.GetAll()
                   .Include(s => s.Information).ThenInclude(s => s.Additional)
                   .Include(s=>s.Booking).ThenInclude(s => s.Goals)
                   .Include(s => s.Releases)
                   .Include(s=>s.EntryStaffFromEntryNavigation).ThenInclude(s=>s.ToEntryNavigation)
                   .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            // 预览在 RecordReadScope 里无跟踪查询，审核单上的 Entry 导航不会被填充。
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }
            //当前词条的视图模型
            var information = InitExamineViewEntryAddinfor(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            var information_examine = InitExamineViewEntryAddinfor(entry);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = information_examine;

                model.AfterModel = information;
            }
            else
            {
                model.BeforeModel = information;
                model.AfterModel = information_examine;
            }
            return true;
        }

        private static ExaminePreDataModel InitExamineViewEntryImages(Entry entry)
        {
            var model = new ExaminePreDataModel();
            foreach (var item in entry.Pictures)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Url = item.Url,
                    Note = item.Note,
                    Priority = item.Priority,
                });
            }

            return model;
        }

        public async Task<bool> GetEstablishImagesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.GetAll()
                  .Include(s => s.Pictures)
                  .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }
            var pictures = InitExamineViewEntryImages(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            var pictures_examine = InitExamineViewEntryImages(entry);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = pictures_examine;
                model.AfterModel = pictures;
            }
            else
            {
                model.BeforeModel = pictures;
                model.AfterModel = pictures_examine;
            }
            return true;
        }

        private ExaminePreDataModel InitExamineViewEntryRelevances(Entry entry)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in entry.Articles)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    article = _appHelper.GetArticleInforTipViewModel(item)
                });

            }

            foreach (var item in entry.Videos)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    video = _appHelper.GetVideoInforTipViewModel(item)
                });

            }

            foreach (var item in entry.EntryRelationFromEntryNavigation)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    entry = _appHelper.GetEntryInforTipViewModel(item.ToEntryNavigation)
                });

            }

            foreach (var item in entry.Outlinks)
            {
                model.Outlinks.Add(new RelevancesKeyValueModel
                {
                    DisplayName = item.Name,
                    DisplayValue = item.BriefIntroduction,
                    Link = item.Link
                });

            }


            return model;
        }

        public async Task<bool> GetEstablishRelevancesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.GetAll()
                    .Include(s => s.Outlinks)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                    .Include(s => s.Articles)
                    .ThenInclude(s => s.CreateUser)
                    .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {

                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }

            //序列化相关性列表
            //先读取词条信息
            var relevances =  InitExamineViewEntryRelevances(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            var relevances_examine =  InitExamineViewEntryRelevances(entry);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = relevances_examine;
                model.AfterModel = relevances;
            }
            else
            {
                model.BeforeModel = relevances;
                model.AfterModel = relevances_examine;
            }
            return true;
        }

        private ExaminePreDataModel InitExamineViewEntryTags(Entry entry)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in entry.Tags)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    tag = _appHelper.GetTagInforTipViewModel(item),
                });
            }
            return model;
        }

        public async Task<bool> GetEstablishTagsExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.GetAll().Include(s => s.Tags).FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }
            var tags = InitExamineViewEntryTags(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            var tags_examine = InitExamineViewEntryTags(entry);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = tags_examine;
                model.AfterModel = tags;
            }
            else
            {
                model.BeforeModel = tags;
                model.AfterModel = tags_examine;
            }

            return true;
        }

        public async Task<bool> GetEstablishMainPageExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }
            var mainpage = entry.MainPage;
            if (examine.IsPassed != true) model.RawBeforeContent = mainpage ?? "";

            await _entryService.UpdateEntryDataAsync(entry, examine);

            var mainpage_examine = entry.MainPage;

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                //序列化数据
                var htmlDiff = new HtmlDiff.HtmlDiff(mainpage_examine ?? "", mainpage ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(mainpage_examine)
                };
            }
            else
            {
                //序列化数据
                var htmlDiff = new HtmlDiff.HtmlDiff(mainpage ?? "", mainpage_examine ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(mainpage)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
            }
            return true;
        }

        private ExaminePreDataModel InitExamineViewEntryAudio(Entry entry)
        {
            var model = new ExaminePreDataModel();

            var audioImage = entry.Audio.OrderByDescending(s => s.Priority).FirstOrDefault(s => string.IsNullOrWhiteSpace(s.Thumbnail) == false)?.Thumbnail;

            foreach (var item in entry.Audio)
            {
                model.Audio.Add(new EditAudioAloneModel
                {
                    Url = item.Url,
                    BriefIntroduction = item.BriefIntroduction,
                    Name = item.Name,
                    Priority = item.Priority,
                    Duration = item.Duration,
                    Thumbnail = _appHelper.GetImagePath(string.IsNullOrWhiteSpace(item.Thumbnail) ? audioImage : item.Thumbnail, "AudioThumbnail.png")
                }) ;
            }

            return model;
        }

        public async Task<bool> GetEstablishAudioExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.GetAll()
                  .Include(s => s.Audio)
                  .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }
            var audio = InitExamineViewEntryAudio(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            var audio_examine = InitExamineViewEntryAudio(entry);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = audio_examine;
                model.AfterModel = audio;
            }
            else
            {
                model.BeforeModel = audio;
                model.AfterModel = audio_examine;
            }
            return true;
        }

        private static ExaminePreDataModel InitExamineViewEntryWebsite(Entry entry)
        {
            var model = new ExaminePreDataModel();
            if (entry.WebsiteAddInfor != null)
            {
                foreach (var item in entry.WebsiteAddInfor.Images)
                {
                    model.Pictures.Add(new PicturesAloneViewModel
                    {
                        Url = item.Url,
                        Note = item.Note,
                        Priority = item.Priority,
                    });
                }

                var texts = new List<KeyValueModel>();

                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.Color) == false)
                {
                    texts.Add(new KeyValueModel
                    {
                        DisplayName = "主题颜色",
                        DisplayValue = entry.WebsiteAddInfor.Color,
                    });
                }
                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.SubTitle) == false)
                {
                    texts.Add(new KeyValueModel
                    {
                        DisplayName = "副标题",
                        DisplayValue = entry.WebsiteAddInfor.SubTitle,
                    });
                }
                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.Impressions) == false)
                {
                    texts.Add(new KeyValueModel
                    {
                        DisplayName = "主题语句",
                        DisplayValue = entry.WebsiteAddInfor.Impressions,
                    });
                }

                model.Texts.Add(new InformationsModel
                {
                    Modifier = "主要信息",
                    Informations = texts
                });

                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.Logo) == false)
                {
                    model.Pictures.Add(new PicturesAloneViewModel
                    {
                        Url = entry.WebsiteAddInfor.Logo,
                        Note = "Logo",
                    });
                }

                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.Html) == false)
                {
                    model.MainPage += $"<h5>自定义html</h5>\n{entry.WebsiteAddInfor.Html}\n";
                }

                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.FirstPage) == false)
                {
                    model.MainPage += $"<h5>首页</h5>\n{entry.WebsiteAddInfor.FirstPage}\n";
                }

                if (string.IsNullOrWhiteSpace(entry.WebsiteAddInfor.Introduction) == false)
                {
                    model.MainPage += $"<h5>介绍</h5>\n{entry.WebsiteAddInfor.Introduction}\n";
                }
            }


            return model;
        }

        public async Task<bool> GetEstablishWebsiteExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Entry;
            var entry = await _entryRepository.GetAll()
                  .Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images)
                  .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
            if (entry == null)
            {
                return false;
            }
            model.ObjectId = entry.Id;
            model.ObjectName = entry.Name;
            model.ObjectBriefIntroduction = entry.BriefIntroduction;
            if (entry.Type is EntryType.Game or EntryType.ProductionGroup)
            {
                model.Image = _appHelper.GetImagePath(entry.MainPicture, "app.png");
            }
            else
            {
                model.Image = _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = true;
            }
            var website = InitExamineViewEntryWebsite(entry);

            //添加修改记录 
            await _entryService.UpdateEntryDataAsync(entry, examine);

            var website_examine = InitExamineViewEntryWebsite(entry);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = website_examine;
                model.AfterModel = website;
            }
            else
            {
                model.BeforeModel = website;
                model.AfterModel = website_examine;
            }
            return true;
        }


        #endregion

        #region 文章

        private ExaminePreDataModel InitExamineViewArticleMain(Article article)
        {
            var model = new ExaminePreDataModel();

            if (string.IsNullOrWhiteSpace(article.MainPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "主图",
                    Url = _appHelper.GetImagePath(article.MainPicture, "app.png"),
                });
            }

            if (string.IsNullOrWhiteSpace(article.BackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "大背景图",
                    Url = _appHelper.GetImagePath(article.BackgroundPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(article.SmallBackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "小背景图",
                    Url = _appHelper.GetImagePath(article.SmallBackgroundPicture, "app.png"),
                });
            }

            var texts = new List<KeyValueModel>();

            if (string.IsNullOrWhiteSpace(article.Name) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "唯一名称",
                    DisplayValue = article.Name,
                });
            }
            if (string.IsNullOrWhiteSpace(article.DisplayName) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "显示名称",
                    DisplayValue = article.DisplayName,
                });
            }

            if (string.IsNullOrWhiteSpace(article.BriefIntroduction) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "简介",
                    DisplayValue = article.BriefIntroduction,
                });
            }
            texts.Add(new KeyValueModel
            {
                DisplayName = "类型",
                DisplayValue = article.Type.GetDisplayName(),
            });
            if (string.IsNullOrWhiteSpace(article.OriginalLink) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "原文链接",
                    DisplayValue = article.OriginalLink,
                });
            }
            if (string.IsNullOrWhiteSpace(article.OriginalAuthor) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "作者",
                    DisplayValue = article.OriginalAuthor,
                });
            }

            if (article.PubishTime != default)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "发布时间",
                    DisplayValue = article.PubishTime.ToString("G"),
                });
            }
            if (article.RealNewsTime != null)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "真实发生时间",
                    DisplayValue = article.RealNewsTime.Value.ToString("G"),
                });
            }
            if (string.IsNullOrWhiteSpace(article.NewsType) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "动态类型",
                    DisplayValue = article.NewsType,
                });
            }
            model.Texts.Add(new InformationsModel
            {
                Modifier = "主要信息",
                Informations = texts
            });

            return model;
        }

        public async Task<bool> GetEditArticleMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Article;
            var article = await _articleRepository.FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
            if (article == null)
            {
                return false;
            }
            model.ObjectId = article.Id;
            model.ObjectName = article.Name;
            model.ObjectBriefIntroduction = article.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(article.MainPicture, "app.png");

            var articleMainBefore = IsCreatingTarget(examine, article.Name)
                ? new ExaminePreDataModel()
                : InitExamineViewArticleMain(article);

            //添加修改记录 
            await _articleService.UpdateArticleData(article, examine);

            //序列化数据
            var articleMain = InitExamineViewArticleMain(article);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);
            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = articleMain;
                model.AfterModel = articleMainBefore;
            }
            else
            {
                model.AfterModel = articleMain;
                model.BeforeModel = articleMainBefore;
            }

            return true;
        }

        private ExaminePreDataModel InitExamineViewArticleRelevances(Article article)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in article.Entries)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    entry = _appHelper.GetEntryInforTipViewModel(item)
                });

            }

            foreach (var item in article.Videos)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    video = _appHelper.GetVideoInforTipViewModel(item)
                });

            }

            foreach (var item in article.ArticleRelationFromArticleNavigation)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    article = _appHelper.GetArticleInforTipViewModel(item.ToArticleNavigation)
                });

            }

            foreach (var item in article.Outlinks)
            {
                model.Outlinks.Add(new RelevancesKeyValueModel
                {
                    DisplayName = item.Name,
                    DisplayValue = item.BriefIntroduction,
                    Link = item.Link
                });

            }


            return model;
        }


        public async Task<bool> GetEditArticleRelevanesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Article;
            var article = await _articleRepository.GetAll()
                .Include(s => s.ArticleRelationFromArticleNavigation).ThenInclude(s => s.ToArticleNavigation)
                .Include(s => s.Entries)
                .Include(s => s.Outlinks)
                .FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
            if (article == null)
            {

                return false;
            }
            model.ObjectId = article.Id;
            model.ObjectName = article.Name;
            model.ObjectBriefIntroduction = article.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(article.MainPicture, "app.png");


            //序列化相关性列表
            //先读取词条信息
            var relevances =  InitExamineViewArticleRelevances(article);

            //添加修改记录 
            await _articleService.UpdateArticleData(article, examine);

            var relevances_examine =  InitExamineViewArticleRelevances(article);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);


            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = relevances_examine;
                model.AfterModel = relevances;
            }
            else
            {
                model.BeforeModel = relevances;
                model.AfterModel = relevances_examine;
            }

            return true;
        }

        public async Task<bool> GetEditArticleMainPageExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Article;
            var article = await _articleRepository.FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
            if (article == null)
            {
                return false;
            }
            model.ObjectId = article.Id;
            model.ObjectName = article.Name;
            model.ObjectBriefIntroduction = article.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(article.MainPicture, "app.png");


            var mainpage = article.MainPage;
            if (examine.IsPassed != true) model.RawBeforeContent = mainpage ?? "";

            await _articleService.UpdateArticleData(article, examine);

            var mainpage_examine = article.MainPage;

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                //序列化数据
                var htmlDiff = new HtmlDiff.HtmlDiff(mainpage_examine ?? "", mainpage ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(mainpage_examine)
                };
            }
            else
            {
                //序列化数据
                var htmlDiff = new HtmlDiff.HtmlDiff(mainpage ?? "", mainpage_examine ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(mainpage)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
            }

            return true;
        }
        #endregion

        #region 标签

        private ExaminePreDataModel InitExamineViewTagMain(Tag tag)
        {
            var model = new ExaminePreDataModel();

            if (string.IsNullOrWhiteSpace(tag.MainPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "主图",
                    Url = _appHelper.GetImagePath(tag.MainPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(tag.Thumbnail) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "缩略图",
                    Url = _appHelper.GetImagePath(tag.Thumbnail, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(tag.BackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "大背景图",
                    Url = _appHelper.GetImagePath(tag.BackgroundPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(tag.SmallBackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "小背景图",
                    Url = _appHelper.GetImagePath(tag.SmallBackgroundPicture, "app.png"),
                });
            }

            var texts = new List<KeyValueModel>();

            if (string.IsNullOrWhiteSpace(tag.Name) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "唯一名称",
                    DisplayValue = tag.Name,
                });
            }
            if (tag.ParentCodeNavigation != null)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "父标签",
                    DisplayValue = tag.ParentCodeNavigation.Name,
                });
            }

            if (string.IsNullOrWhiteSpace(tag.BriefIntroduction) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "简介",
                    DisplayValue = tag.BriefIntroduction,
                });
            }

            if (texts.Count > 0)
            {
                model.Texts.Add(new InformationsModel
                {
                    Modifier = "主要信息",
                    Informations = texts
                });
            }
            if (tag.ParentCodeNavigation != null)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    tag = _appHelper.GetTagInforTipViewModel(tag.ParentCodeNavigation),
                });
            }

            return model;
        }

        public async Task<bool> GetEditTagMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Tag;
            var tag = await _tagRepository.GetAll().Include(s => s.ParentCodeNavigation).FirstOrDefaultAsync(s => s.Id == examine.TagId);
            if (tag == null)
            {
                return false;
            }
            model.ObjectId = tag.Id;
            model.ObjectName = tag.Name;
            model.ObjectBriefIntroduction = tag.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(tag.MainPicture, "app.png");

            var entryMainBefore = IsCreatingTarget(examine, tag.Name)
                ? new ExaminePreDataModel()
                : InitExamineViewTagMain(tag);

            //添加修改记录 
            await _tagService.UpdateTagDataAsync(tag, examine);

            //序列化数据
            var entryMain = InitExamineViewTagMain(tag);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = entryMain;
                model.AfterModel = entryMainBefore;
            }
            else
            {
                model.AfterModel = entryMain;
                model.BeforeModel = entryMainBefore;
            }
            return true;
        }


        private ExaminePreDataModel InitExamineViewEditChildTags(Tag tag)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in tag.InverseParentCodeNavigation)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    tag = _appHelper.GetTagInforTipViewModel(item)
                });
            }
            return model;
        }

        public async Task<bool> GetEditTagChildTagsExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Tag;
            var tag = await _tagRepository.GetAll().Include(s => s.InverseParentCodeNavigation).FirstOrDefaultAsync(s => s.Id == examine.TagId);
            if (tag == null)
            {
                return false;
            }
            model.ObjectId = tag.Id;
            model.ObjectName = tag.Name;
            model.ObjectBriefIntroduction = tag.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(tag.MainPicture, "app.png");

            //序列化相关性列表
            //先读取词条信息
            var relevances = InitExamineViewEditChildTags(tag);

            //添加修改记录 
            await _tagService.UpdateTagDataAsync(tag, examine);

            var relevances_examine = InitExamineViewEditChildTags(tag);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = relevances_examine;
                model.AfterModel = relevances;
            }
            else
            {
                model.BeforeModel = relevances;
                model.AfterModel = relevances_examine;
            }
            return true;
        }


        private ExaminePreDataModel InitExamineViewEditChildEntries(Tag tag)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in tag.Entries)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    entry =  _appHelper.GetEntryInforTipViewModel(item)
                });
            }
            return model;
        }

        public async Task<bool> GetEditTagChildEntriesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Tag;
            var tag = await _tagRepository.GetAll().Include(s => s.Entries).FirstOrDefaultAsync(s => s.Id == examine.TagId);
            if (tag == null)
            {
                return false;
            }
            model.ObjectId = tag.Id;
            model.ObjectName = tag.Name;
            model.ObjectBriefIntroduction = tag.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(tag.MainPicture, "app.png");

            //序列化相关性列表
            //先读取词条信息
            var relevances =  InitExamineViewEditChildEntries(tag);

            //添加修改记录 
            await _tagService.UpdateTagDataAsync(tag, examine);

            var relevances_examine =  InitExamineViewEditChildEntries(tag);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = relevances_examine;
                model.AfterModel = relevances;
            }
            else
            {
                model.BeforeModel = relevances;
                model.AfterModel = relevances_examine;
            }
            return true;
        }


        #endregion

        #region 评论

        public async Task<bool> GetPubulishCommentExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Comment;
            var comment = await _commentRepository.GetAll().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == examine.CommentId);
            if (comment == null)
            {
                return false;
            }
            model.ObjectId = comment.Id;
            model.Image = _appHelper.GetImagePath("", "app.png");

            //序列化数据
            CommentText commentText = null;
            using (TextReader str = new StringReader(examine.Context))
            {
                var serializer = new JsonSerializer();
                commentText = (CommentText)serializer.Deserialize(str, typeof(CommentText));
            }

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            model.AfterModel.Texts.Add(new InformationsModel
            {
                Modifier = "主要信息",
                Informations = new List<KeyValueModel>
                {
                    new KeyValueModel
                    {
                        DisplayName="时间",
                        DisplayValue=commentText.CommentTime.ToString("G"),
                    },
                    new KeyValueModel
                    {
                        DisplayName="类型",
                        DisplayValue=commentText.Type.GetDisplayName()
                    },
                    new KeyValueModel
                    {
                        DisplayName="目标Id",
                        DisplayValue=commentText.ObjectId
                    },
                }
            });

            model.AfterModel.MainPage = _appHelper.MarkdownToHtml(commentText.Text);

            while (commentText.Type == CommentType.ReplyComment)
            {
                var item = await _commentRepository.GetAll()
                    .Include(s => s.ParentCodeNavigation)
                    .FirstOrDefaultAsync(s => s.Id.ToString() == commentText.ObjectId);
                commentText.Type = item.Type;
                commentText.ObjectId = item.Type switch
                {
                    CommentType.ReplyComment => item.ParentCodeNavigation.Id.ToString(),
                    CommentType.CommentEntries => item.EntryId.ToString(),
                    CommentType.CommentArticle => item.ArticleId.ToString(),
                    CommentType.CommentPeriphery => item.PeripheryId.ToString(),
                    _ => null
                };
            }

            if (commentText.Type == CommentType.CommentArticle)
            {
                var item = await _articleRepository.FirstOrDefaultAsync(s => s.Id.ToString() == commentText.ObjectId);
                if (item != null)
                {
                    model.AfterModel.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                    {
                        article = _appHelper.GetArticleInforTipViewModel(item)
                    });
                    model.ObjectBriefIntroduction = item.BriefIntroduction;
                    model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");

                }
            }
            else if (commentText.Type == CommentType.CommentEntries)
            {
                var item = await _entryRepository.FirstOrDefaultAsync(s => s.Id.ToString() == commentText.ObjectId);
                if (item != null)
                {
                    model.AfterModel.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                    {
                        entry =  _appHelper.GetEntryInforTipViewModel(item)
                    });
                    model.ObjectBriefIntroduction = item.BriefIntroduction;
                    if (item.Type is EntryType.Game or EntryType.ProductionGroup)
                    {
                        model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");
                    }
                    else
                    {
                        model.Image = _appHelper.GetImagePath(item.Thumbnail, "user.png");
                        model.IsThumbnail = true;
                    }
                }
            }
            else if (commentText.Type == CommentType.CommentPeriphery)
            {
                var item = await _peripheryRepository.FirstOrDefaultAsync(s => s.Id.ToString() == commentText.ObjectId);
                if (item != null)
                {
                    model.AfterModel.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                    {
                        periphery = _appHelper.GetPeripheryInforTipViewModel(item)
                    });
                    model.ObjectBriefIntroduction = item.BriefIntroduction;
                    model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");
                }
            }

            if (examine.IsPassed == true)
            {
                model.BeforeModel = model.AfterModel;
            }
            return true;
        }

        #endregion

        #region 消歧义页
        public async Task<bool> GetDisambigMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Disambig;
            var disambig = await _disambigRepository.FirstOrDefaultAsync(s => s.Id == examine.DisambigId);
            if (disambig == null)
            {
                return false;
            }
            model.ObjectId = disambig.Id;
            model.ObjectName = disambig.Name;
            //序列化数据
            DisambigMain disambigMain = null;
            using (TextReader str = new StringReader(examine.Context))
            {
                var serializer = new JsonSerializer();
                disambigMain = (DisambigMain)serializer.Deserialize(str, typeof(DisambigMain));
            }

            var disambigMainBefore = new DisambigMain
            {
                Name = disambig.Name,
                BriefIntroduction = disambig.BriefIntroduction,
                MainPicture = _appHelper.GetImagePath(disambig.MainPicture, "app.png"),
                BackgroundPicture = _appHelper.GetImagePath(disambig.BackgroundPicture, "background.png"),
                SmallBackgroundPicture = _appHelper.GetImagePath(disambig.SmallBackgroundPicture, "background.png"),
            };
            disambigMain.MainPicture = _appHelper.GetImagePath(disambigMain.MainPicture, "app.png");
            disambigMain.BackgroundPicture = _appHelper.GetImagePath(disambigMain.BackgroundPicture, "background.png");
            disambigMain.SmallBackgroundPicture = _appHelper.GetImagePath(disambigMain.SmallBackgroundPicture, "background.png");

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                var htmlDiff = new HtmlDiff.HtmlDiff(disambigMain.Name ?? "", disambig.Name ?? "");
                model.EditOverview = "<h5>名称</h5>" + "<h5>" + htmlDiff.Build().Replace("\r\n", "<br>") + "</h5>";


                htmlDiff = new HtmlDiff.HtmlDiff(disambigMain.BriefIntroduction ?? "", disambig.BriefIntroduction ?? "");
                model.EditOverview += "<h5>简介</h5>" + "<h5>" + htmlDiff.Build().Replace("\r\n", "<br>") + "</h5>";

                //model.BeforeModel = disambigMain;
                //model.AfterModel = disambigMainBefore;
            }
            else
            {
                var htmlDiff = new HtmlDiff.HtmlDiff(disambig.Name ?? "", disambigMain.Name ?? "");
                model.EditOverview = "<h5>名称</h5>" + "<h5>" + htmlDiff.Build().Replace("\r\n", "<br>") + "</h5>";

                htmlDiff = new HtmlDiff.HtmlDiff(disambig.BriefIntroduction ?? "", disambigMain.BriefIntroduction ?? "");
                model.EditOverview += "<h5>简介</h5>" + "<h5>" + htmlDiff.Build().Replace("\r\n", "<br>") + "</h5>";


                //model.AfterModel = disambigMain;
                //model.BeforeModel = disambigMainBefore;
            }

            return true;
        }

        public async Task<bool> GetDisambigRelevancesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Disambig;
            var disambig = await _disambigRepository.GetAll()
                 .Include(s => s.Entries).Include(s => s.Articles)
                 .FirstOrDefaultAsync(s => s.Id == examine.DisambigId);
            if (disambig == null)
            {

                return false;
            }
            model.ObjectId = disambig.Id;
            model.ObjectName = disambig.Name;
            //序列化相关性列表
            //先读取词条信息
            var disambigAloneModels = new List<DisambigAloneModel>();
            foreach (var item in disambig.Entries)
            {
                disambigAloneModels.Add(new DisambigAloneModel { entry =  _appHelper.GetEntryInforTipViewModel(item) });
            }
            foreach (var item in disambig.Articles)
            {
                disambigAloneModels.Add(new DisambigAloneModel { article = _appHelper.GetArticleInforTipViewModel(item) });
            }

            //序列化相关性列表
            //先读取词条信息
            var disambigAloneModels_examine = new List<DisambigAloneModel>();
            foreach (var item in disambigAloneModels)
            {
                disambigAloneModels_examine.Add(item);
            }

            //再读取当前用户等待审核的信息
            //序列化数据
            DisambigRelevances disambigRelevances = null;
            using (TextReader str = new StringReader(examine.Context))
            {
                var serializer = new JsonSerializer();
                disambigRelevances = (DisambigRelevances)serializer.Deserialize(str, typeof(DisambigRelevances));
            }
            foreach (var item in disambigRelevances.Relevances)
            {
                var isAdd = false;

                //遍历信息列表寻找关键词
                if (item.Type == DisambigRelevanceType.Entry)
                {
                    foreach (var infor in disambigAloneModels_examine.Where(s => s.entry != null))
                    {
                        //如果关键词相同
                        if (infor.entry.Id == item.EntryId)
                        {
                            if (item.IsDelete == true)
                            {
                                _ = disambigAloneModels_examine.Remove(infor);

                            }
                            isAdd = true;
                            break;
                        }
                    }

                }
                else if (item.Type == DisambigRelevanceType.Article)
                {
                    foreach (var infor in disambigAloneModels_examine.Where(s => s.article != null))
                    {
                        //如果关键词相同
                        if (infor.article.Id == item.EntryId)
                        {
                            if (item.IsDelete == true)
                            {
                                _ = disambigAloneModels_examine.Remove(infor);

                            }
                            isAdd = true;
                            break;
                        }
                    }

                }
                if (isAdd == false && item.IsDelete == false)
                {
                    if (item.Type == DisambigRelevanceType.Entry)
                    {
                        var temp = await _entryRepository.GetAll().Where(s => s.Id == item.EntryId).FirstOrDefaultAsync();
                        if (temp != null)
                        {
                            disambigAloneModels_examine.Add(new DisambigAloneModel { entry =  _appHelper.GetEntryInforTipViewModel(temp) });
                        }
                    }
                    else if (item.Type == DisambigRelevanceType.Article)
                    {
                        var temp = await _articleRepository.GetAll().Where(s => s.Id == item.EntryId).FirstOrDefaultAsync();
                        if (temp != null)
                        {
                            disambigAloneModels_examine.Add(new DisambigAloneModel { article = _appHelper.GetArticleInforTipViewModel(temp) });
                        }
                    }
                }

            }

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            ////判断是否是等待审核状态
            //if (examine.IsPassed == true)
            //{
            //    model.BeforeModel = disambigAloneModels_examine;
            //    model.AfterModel = disambigAloneModels;
            //}
            //else
            //{
            //    model.BeforeModel = disambigAloneModels;
            //    model.AfterModel = disambigAloneModels_examine;
            //}

            return true;
        }

        #endregion

        #region 用户

        public bool GetUserMainPageExamineView(ExamineViewModel model, Examine examine)
        {
            if (examine.IsPassed != true) model.RawBeforeContent = examine.ApplicationUser.MainPageContext ?? "";
            model.Type = ExaminedNormalListModelType.User;
            //model.ObjectId = examine.ApplicationUser.Id;
            model.ObjectName = examine.ApplicationUser.UserName;
            model.ObjectBriefIntroduction = examine.ApplicationUser.PersonalSignature;
            model.Image = _appHelper.GetImagePath(examine.ApplicationUser.PhotoPath, "user.png");
            model.IsThumbnail = true;

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                var htmlDiff = new HtmlDiff.HtmlDiff(examine.Context ?? "", examine.ApplicationUser.MainPageContext ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.ApplicationUser.MainPageContext)
                };
            }
            else
            {
                var htmlDiff = new HtmlDiff.HtmlDiff(examine.ApplicationUser.MainPageContext ?? "", examine.Context ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.ApplicationUser.MainPageContext)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
            }

            return true;
        }

        private ExaminePreDataModel InitExamineViewUserMain(ApplicationUser user)
        {
            var model = new ExaminePreDataModel();

            if (string.IsNullOrWhiteSpace(user.PhotoPath) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "头像",
                    Url = _appHelper.GetImagePath(user.PhotoPath, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(user.BackgroundImage) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "空间头图",
                    Url = _appHelper.GetImagePath(user.BackgroundImage, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(user.MBgImage) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "大背景图",
                    Url = _appHelper.GetImagePath(user.MBgImage, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(user.SBgImage) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "小背景图",
                    Url = _appHelper.GetImagePath(user.SBgImage, "app.png"),
                });
            }

            var texts = new List<KeyValueModel>();

            if (string.IsNullOrWhiteSpace(user.UserName) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "用户名",
                    DisplayValue = user.UserName,
                });
            }
            if (string.IsNullOrWhiteSpace(user.PersonalSignature) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "个性签名",
                    DisplayValue = user.PersonalSignature,
                });
            }


            model.Texts.Add(new InformationsModel
            {
                Modifier = "主要信息",
                Informations = texts
            });

            return model;
        }

        public async Task<bool> GetEditUserMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.User;

            model.ObjectName = examine.ApplicationUser.UserName;
            model.ObjectBriefIntroduction = examine.ApplicationUser.PersonalSignature;
            model.Image = _appHelper.GetImagePath(examine.ApplicationUser.PhotoPath, "user.png");
            model.IsThumbnail = true;

            //序列化数据
            var userMainBefore = InitExamineViewUserMain(examine.ApplicationUser);

            //添加修改记录 
            await _userService.UpdateUserData(examine.ApplicationUser, examine);

            //序列化数据
            var userMain = InitExamineViewUserMain(examine.ApplicationUser);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);


            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = userMain;
                model.AfterModel = userMainBefore;
            }
            else
            {
                model.BeforeModel = userMainBefore;
                model.AfterModel = userMain;
            }
            return true;
        }

        #endregion

        #region 周边

        private ExaminePreDataModel InitExamineViewPeripheryMain(Periphery periphery)
        {
            var model = new ExaminePreDataModel();

            if (string.IsNullOrWhiteSpace(periphery.MainPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "主图",
                    Url = _appHelper.GetImagePath(periphery.MainPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.Thumbnail) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "缩略图图",
                    Url = _appHelper.GetImagePath(periphery.MainPicture, "app.png"),
                });
            }

            if (string.IsNullOrWhiteSpace(periphery.BackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "大背景图",
                    Url = _appHelper.GetImagePath(periphery.BackgroundPicture, "app.png"),
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.SmallBackgroundPicture) == false)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Note = "小背景图",
                    Url = _appHelper.GetImagePath(periphery.SmallBackgroundPicture, "app.png"),
                });
            }

            var texts = new List<KeyValueModel>();

            if (string.IsNullOrWhiteSpace(periphery.Name) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "唯一名称",
                    DisplayValue = periphery.Name,
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.DisplayName) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "显示名称",
                    DisplayValue = periphery.DisplayName,
                });
            }

            if (string.IsNullOrWhiteSpace(periphery.BriefIntroduction) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "简介",
                    DisplayValue = periphery.BriefIntroduction,
                });
            }
            texts.Add(new KeyValueModel
            {
                DisplayName = "类型",
                DisplayValue = periphery.Type.GetDisplayName(),
            });
            if (periphery.PageCount > 0)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "页数",
                    DisplayValue = periphery.PageCount.ToString(),
                });
            }
            if (periphery.SongCount > 0)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "歌曲数",
                    DisplayValue = periphery.SongCount.ToString(),
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.Material) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "材质",
                    DisplayValue = periphery.Material,
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.Author) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "作者",
                    DisplayValue = periphery.Author,
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.Price) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "价格",
                    DisplayValue = periphery.Price
                });
            }

            if (string.IsNullOrWhiteSpace(periphery.IndividualParts) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "独立部件数量",
                    DisplayValue = periphery.IndividualParts
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.Brand) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "品牌",
                    DisplayValue = periphery.Brand
                });
            }
            if (periphery.IsAvailableItem)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "是否为装饰品",
                    DisplayValue = "是"
                });
            }
            if (periphery.IsReprint)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "是否再版",
                    DisplayValue = "是"
                });
            }
            if (string.IsNullOrWhiteSpace(periphery.Size) == false)
            {
                texts.Add(new KeyValueModel
                {
                    DisplayName = "尺寸",
                    DisplayValue = periphery.Size
                });
            }

            model.Texts.Add(new InformationsModel
            {
                Modifier = "主要信息",
                Informations = texts
            });

            return model;

        }

        public async Task<bool> GetEditPeripheryMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Periphery;
            var periphery = await _peripheryRepository.FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
            if (periphery == null)
            {
                return false;
            }
            model.ObjectId = periphery.Id;
            model.ObjectName = periphery.Name;
            model.ObjectBriefIntroduction = periphery.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(periphery.MainPicture, "app.png");


            var entryMainBefore = IsCreatingTarget(examine, periphery.Name)
                ? new ExaminePreDataModel()
                : InitExamineViewPeripheryMain(periphery);

            //添加修改记录 
            await _peripheryService.UpdatePeripheryDataAsync(periphery, examine);

            //序列化数据
            var entryMain = InitExamineViewPeripheryMain(periphery);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);


            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = entryMain;
                model.AfterModel = entryMainBefore;
            }
            else
            {
                model.AfterModel = entryMain;
                model.BeforeModel = entryMainBefore;
            }
            return true;
        }


        private static ExaminePreDataModel InitExamineViewPeripheryImages(Periphery periphery)
        {
            var model = new ExaminePreDataModel();
            foreach (var item in periphery.Pictures)
            {
                model.Pictures.Add(new PicturesAloneViewModel
                {
                    Url = item.Url,
                    Note = item.Note,
                    Priority = item.Priority,
                });
            }

            return model;
        }

        public async Task<bool> GetEditPeripheryImagesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Periphery;
            var periphery = await _peripheryRepository.GetAll().Include(s => s.Pictures).FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
            if (periphery == null)
            {
                return false;
            }
            model.ObjectId = periphery.Id;
            model.ObjectName = periphery.Name;
            model.ObjectBriefIntroduction = periphery.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(periphery.MainPicture, "app.png");


            var pictures = InitExamineViewPeripheryImages(periphery);

            //添加修改记录 
            await _peripheryService.UpdatePeripheryDataAsync(periphery, examine);

            var pictures_examine = InitExamineViewPeripheryImages(periphery);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = pictures_examine;
                model.AfterModel = pictures;
            }
            else
            {
                model.BeforeModel = pictures;
                model.AfterModel = pictures_examine;
            }
            return true;
        }

        private ExaminePreDataModel InitExamineViewPeripheryRelatedEntries(Periphery periphery)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in periphery.RelatedEntries)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    entry =  _appHelper.GetEntryInforTipViewModel(item)
                });

            }

            return model;
        }

        public async Task<bool> GetEditPeripheryRelatedEntriesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Periphery;
            var periphery = await _peripheryRepository.GetAll().Include(s => s.RelatedEntries).FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
            if (periphery == null)
            {
                return false;
            }
            model.ObjectId = periphery.Id;
            model.ObjectName = periphery.Name;
            model.ObjectBriefIntroduction = periphery.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(periphery.MainPicture, "app.png");


            //序列化相关性列表
            //先读取词条信息
            var relevances =  InitExamineViewPeripheryRelatedEntries(periphery);

            //添加修改记录 
            await _peripheryService.UpdatePeripheryDataAsync(periphery, examine);

            var relevances_examine =  InitExamineViewPeripheryRelatedEntries(periphery);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = relevances_examine;
                model.AfterModel = relevances;
            }
            else
            {
                model.BeforeModel = relevances;
                model.AfterModel = relevances_examine;
            }
            return true;
        }

        private ExaminePreDataModel InitExamineViewPeripheryRelatedPeripheries(Periphery periphery)
        {
            var model = new ExaminePreDataModel();

            foreach (var item in periphery.PeripheryRelationFromPeripheryNavigation)
            {
                model.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    periphery = _appHelper.GetPeripheryInforTipViewModel(item.ToPeripheryNavigation)
                });

            }

            return model;
        }

        public async Task<bool> GetEditPeripheryRelatedPeripheriesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Periphery;
            var periphery = await _peripheryRepository.GetAll()
                .Include(s => s.PeripheryRelationFromPeripheryNavigation).ThenInclude(s => s.ToPeripheryNavigation)
                .Include(s => s.PeripheryRelationToPeripheryNavigation)
                .FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
            if (periphery == null)
            {
                return false;
            }
            model.ObjectId = periphery.Id;
            model.ObjectName = periphery.Name;
            model.ObjectBriefIntroduction = periphery.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(periphery.MainPicture, "app.png");


            //序列化相关性列表
            //先读取词条信息
            var relevances = InitExamineViewPeripheryRelatedPeripheries(periphery);

            //添加修改记录 
            await _peripheryService.UpdatePeripheryDataAsync(periphery, examine);

            var relevances_examine = InitExamineViewPeripheryRelatedPeripheries(periphery);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = relevances_examine;
                model.AfterModel = relevances;
            }
            else
            {
                model.BeforeModel = relevances;
                model.AfterModel = relevances_examine;
            }
            return true;
        }


        #endregion

        #region 游玩记录

        public async Task<bool> GetEditPlayedGameMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.PlayedGame;
            var playedGame = await _playedGameRepository.GetAll().AsNoTracking()
                .Include(s => s.Entry)
                .FirstOrDefaultAsync(s => s.Id == examine.PlayedGameId);
            if (playedGame == null)
            {
                return false;
            }
            model.ObjectId = playedGame.Id;
            model.Image = _appHelper.GetImagePath("", "app.png");

            //序列化数据
            PlayedGameMain playedGameMain = null;
            using (TextReader str = new StringReader(examine.Context))
            {
                var serializer = new JsonSerializer();
                playedGameMain = (PlayedGameMain)serializer.Deserialize(str, typeof(PlayedGameMain));
            }

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            if (playedGame.Entry != null)
            {
                model.AfterModel.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    entry =  _appHelper.GetEntryInforTipViewModel(playedGame.Entry)
                });
                model.ObjectBriefIntroduction = playedGame.Entry.BriefIntroduction;

                model.Image = _appHelper.GetImagePath(playedGame.Entry.MainPicture, "app.png");
            }

            model.AfterModel.Texts.Add(new InformationsModel
            {
                Modifier = "主要信息",
                Informations = new List<KeyValueModel>
                {
                    new KeyValueModel
                    {
                        DisplayName="评语",
                        DisplayValue=playedGameMain.PlayImpressions
                    },
                    new KeyValueModel
                    {
                        DisplayName="是否公开",
                        DisplayValue=playedGameMain.ShowPublicly?"是":"否"
                    },
                    new KeyValueModel
                    {
                        DisplayName="游戏",
                        DisplayValue=playedGame.Entry.DisplayName
                    },
                }
            });

            if (examine.IsPassed == true)
            {
                model.BeforeModel = model.AfterModel;
            }
            return true;
        }

        #endregion

        #region 申请认证

        public async Task<bool> GetEditUserCertificationMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.UserCertification;

            var userCertification = await _userCertificationRepository.GetAll().AsNoTracking()
                .Include(s => s.ApplicationUser)
                .FirstOrDefaultAsync(s => s.ApplicationUserId == examine.ApplicationUserId);

            if (userCertification == null)
            {
                return false;
            }

            model.ObjectName = userCertification.ApplicationUser.UserName;
            model.ObjectBriefIntroduction = userCertification.ApplicationUser.PersonalSignature;
            model.Image = _appHelper.GetImagePath(userCertification.ApplicationUser?.PhotoPath, "user.png");
            model.IsThumbnail = true;

            //序列化数据
            UserCertificationMain userCertificationMain = null;
            using (TextReader str = new StringReader(examine.Context))
            {
                var serializer = new JsonSerializer();
                userCertificationMain = (UserCertificationMain)serializer.Deserialize(str, typeof(UserCertificationMain));
            }

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            var entry = await _entryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == userCertificationMain.EntryId);

            if (entry != null)
            {
                model.AfterModel.Relevances.Add(new DataModel.ViewModel.Search.SearchAloneModel
                {
                    entry = _appHelper.GetEntryInforTipViewModel(entry)
                });
            }

            model.AfterModel.Texts.Add(new InformationsModel
            {
                Modifier = "申请认证",
                Informations = new List<KeyValueModel>
                {
                    new KeyValueModel
                    {
                        DisplayName="认证词条",
                        DisplayValue=entry.DisplayName
                    },
                    new KeyValueModel
                    {
                        DisplayName="用户名",
                        DisplayValue=userCertification.ApplicationUser.UserName
                    },
                    new KeyValueModel
                    {
                        DisplayName="用户Id",
                        DisplayValue=userCertification.ApplicationUserId
                    }
                }
            });

            model.AfterModel.MainPage = _appHelper.MarkdownToHtml(examine.Note);

            if (examine.IsPassed == true)
            {
                model.BeforeModel = model.AfterModel;
            }
            return true;
        }

        #endregion

        #region 视频
      

        public async Task<bool> GetEditVideoMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Video;
            var item = await _videoRepository.FirstOrDefaultAsync(s => s.Id == examine.VideoId);
            if (item == null)
            {
                return false;
            }
            model.ObjectId = item.Id;
            model.ObjectName = item.Name;
            model.ObjectBriefIntroduction = item.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");

            var viewBefore = IsCreatingTarget(examine, item.Name)
                ? new ExaminePreDataModel()
                : _videoService.GetExamineViewMain(item);

            //添加修改记录 
            await _videoService.UpdateData(item, examine);

            //序列化数据
            var viewAfter = _videoService.GetExamineViewMain(item);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);
            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = viewAfter;
                model.AfterModel = viewBefore;
            }
            else
            {
                model.AfterModel = viewAfter;
                model.BeforeModel = viewBefore;
            }

            return true;
        }

        public async Task<bool> GetEditVideoRelevanesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Video;
            var item = await _videoRepository.GetAll()
                .Include(s => s.VideoRelationFromVideoNavigation).ThenInclude(s => s.ToVideoNavigation)
                .Include(s => s.Entries)
                  .Include(s => s.Articles)
                .Include(s => s.Outlinks)
                .FirstOrDefaultAsync(s => s.Id == examine.VideoId);
            if (item == null)
            {

                return false;
            }
            model.ObjectId = item.Id;
            model.ObjectName = item.Name;
            model.ObjectBriefIntroduction = item.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");


            //序列化相关性列表
            //先读取词条信息
            var viewBefore = _videoService.GetExamineViewRelevances(item);

            //添加修改记录 
            await _videoService.UpdateData(item, examine);

            var viewAfter = _videoService.GetExamineViewRelevances(item);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);


            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = viewAfter;
                model.AfterModel = viewBefore;
            }
            else
            {
                model.BeforeModel = viewBefore;
                model.AfterModel = viewAfter;
            }

            return true;
        }

        public async Task<bool> GetEditVideoMainPageExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Video;
            var item = await _videoRepository.FirstOrDefaultAsync(s => s.Id == examine.VideoId);
            if (item == null)
            {
                return false;
            }
            model.ObjectId = item.Id;
            model.ObjectName = item.Name;
            model.ObjectBriefIntroduction = item.BriefIntroduction;
            model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");


            var viewBefore = item.MainPage;
            if (examine.IsPassed != true) model.RawBeforeContent = viewBefore ?? "";

            await _videoService.UpdateData(item, examine);

            var viewAfter = item.MainPage;

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                //序列化数据
                var htmlDiff = new HtmlDiff.HtmlDiff(viewAfter ?? "", viewBefore ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(viewAfter)
                };
            }
            else
            {
                //序列化数据
                var htmlDiff = new HtmlDiff.HtmlDiff(viewBefore ?? "", viewAfter ?? "");
                model.EditOverview = htmlDiff.Build().Replace("\r\n", "<br>");
                model.BeforeModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(viewBefore)
                };
                model.AfterModel = new ExaminePreDataModel
                {
                    MainPage = _appHelper.MarkdownToHtml(examine.Context)
                };
            }

            return true;
        }

        public async Task<bool> GetEditVideoImagesExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.Video;
            var item = await _videoRepository.GetAll()
                  .Include(s => s.Pictures)
                  .FirstOrDefaultAsync(s => s.Id == examine.VideoId);
            if (item == null)
            {
                return false;
            }
            model.ObjectId = item.Id;
            model.ObjectName = item.Name;
            model.ObjectBriefIntroduction = item.BriefIntroduction;
       
                model.Image = _appHelper.GetImagePath(item.MainPicture, "app.png");
           
            var viewBefore = _videoService.GetExamineViewImages(item);

            //添加修改记录 
            await _videoService.UpdateData(item, examine);

            var viewAfter = _videoService.GetExamineViewImages(item);

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            //判断是否是等待审核状态
            if (examine.IsPassed == true)
            {
                model.BeforeModel = viewAfter;
                model.AfterModel = viewBefore;
            }
            else
            {
                model.BeforeModel = viewBefore;
                model.AfterModel = viewAfter;
            }
            return true;
        }

        #endregion

        #region 收藏夹

        public async Task<bool> GetEditFavoriteFolderMainExamineView(ExamineViewModel model, Examine examine)
        {
            model.Type = ExaminedNormalListModelType.FavoriteFolder;
            var item = await _favoriteFolderRepository.GetAll().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == examine.FavoriteFolderId);

            if (item == null)
            {
                return false;
            }
            model.ObjectId = item.Id;
            model.Image = _appHelper.GetImagePath(item.MainImage, "app.png");

            //序列化数据
            FavoriteFolderMain favoriteFolderMain = null;
            using (TextReader str = new StringReader(examine.Context))
            {
                var serializer = new JsonSerializer();
                favoriteFolderMain = (FavoriteFolderMain)serializer.Deserialize(str, typeof(FavoriteFolderMain));
            }

            //json格式化
            model.EditOverview = _appHelper.GetJsonStringView(examine.Context);

            var informationsModel = new InformationsModel
            {
                Modifier = "主要信息"
            };

            if(string.IsNullOrWhiteSpace(favoriteFolderMain.MainImage)==false)
            {
                model.AfterModel.Pictures.Add(new PicturesAloneViewModel
                {
                    Url = favoriteFolderMain.MainImage
                });
            }
            if(string.IsNullOrWhiteSpace(favoriteFolderMain.Name)==false)
            {
                informationsModel.Informations.Add(new KeyValueModel
                {
                    DisplayName = "名称",
                    DisplayValue = favoriteFolderMain.Name
                });
            }
            if (string.IsNullOrWhiteSpace(favoriteFolderMain.BriefIntroduction) == false)
            {
                informationsModel.Informations.Add(new KeyValueModel
                {
                    DisplayName = "简介",
                    DisplayValue = favoriteFolderMain.BriefIntroduction
                });
            }

            model.AfterModel.Texts.Add(informationsModel);

            if (examine.IsPassed == true)
            {
                model.BeforeModel = model.AfterModel;
            }
            return true;
        }

        #endregion


        #endregion

        #region 使审核记录真实作用在目标上

        public async Task ApplyEditRecordToObject(object entry,object examine, Operation operation)
        {
            using var boundary = new EditWriteBoundary(_dbContext, entry, operation, examine);
            switch (operation)
            {
                case Operation.EstablishMain:
                    await ExamineEstablishMainAsync(entry as Entry, examine as ExamineMain);
                    break;
                case Operation.EstablishAddInfor:
                    await ExamineEstablishAddInforAsync(entry as Entry, examine as EntryAddInfor);
                    break;
                case Operation.EstablishImages:
                    await ExamineEstablishImagesAsync(entry as Entry, examine as EntryImages);
                    break;
                case Operation.EstablishRelevances:
                    await ExamineEstablishRelevancesAsync(entry as Entry, examine as EntryRelevances);
                    break;
                case Operation.EstablishTags:
                    await ExamineEstablishTagsAsync(entry as Entry, examine as EntryTags);
                    break;
                case Operation.EstablishMainPage:
                    await ExamineEstablishMainPageAsync(entry as Entry, examine as string);
                    break;
                case Operation.EstablishAudio:
                    await ExamineEstablishAudioAsync(entry as Entry, examine as EntryAudioExamineModel);
                    break;
                case Operation.EditArticleMain:
                    await ExamineEditArticleMainAsync(entry as Article, examine as ExamineMain);
                    break;
                case Operation.EditArticleRelevanes:
                    await ExamineEditArticleRelevancesAsync(entry as Article, examine as ArticleRelevances);
                    break;
                case Operation.EditArticleMainPage:
                    await ExamineEditArticleMainPageAsync(entry as Article, examine as string);
                    break;
                case Operation.EditTagMain:
                    await ExamineEditTagMainAsync(entry as Tag, examine as ExamineMain);
                    break;
                case Operation.EditTagChildTags:
                    await ExamineEditTagChildTagsAsync(entry as Tag, examine as TagChildTags);
                    break;
                case Operation.EditTagChildEntries:
                    await ExamineEditTagChildEntriesAsync(entry as Tag, examine as TagChildEntries);
                    break;
                case Operation.DisambigMain:
                    await ExamineEditDisambigMainAsync(entry as Disambig, examine as DisambigMain);
                    break;
                case Operation.DisambigRelevances:
                    await ExamineEditDisambigRelevancesAsync(entry as Disambig, examine as DisambigRelevances);
                    break;
                case Operation.EditUserMain:
                    await ExamineEditUserMainAsync(entry as ApplicationUser, examine as UserMain);
                    break;
                case Operation.UserMainPage:
                    await ExamineEditUserMainPageAsync(entry as ApplicationUser, examine as string);
                    break;
                case Operation.EditPeripheryMain:
                    await ExamineEditPeripheryMainAsync(entry as Periphery, examine as ExamineMain);
                    break;
                case Operation.EditPeripheryImages:
                    await ExamineEditPeripheryImagesAsync(entry as Periphery, examine as PeripheryImages);
                    break;
                case Operation.EditPeripheryRelatedEntries:
                    await ExamineEditPeripheryRelatedEntriesAsync(entry as Periphery, examine as PeripheryRelatedEntries);
                    break;
                case Operation.EditPeripheryRelatedPeripheries:
                    await ExamineEditPeripheryRelatedPeripheriesAsync(entry as Periphery, examine as PeripheryRelatedPeripheries);
                    break;
                case Operation.PubulishComment:
                    await ExaminePublishCommentTextAsync(entry as Comment, examine as CommentText);
                    break;
                case Operation.EditPlayedGameMain:
                    await ExamineEditPlayedGameMainAsync(entry as PlayedGame, examine as PlayedGameMain);
                    break;
                case Operation.EditFavoriteFolderMain:
                    await ExamineEditFavoriteFolderMainAsync(entry as FavoriteFolder, examine as FavoriteFolderMain);
                    break;
                case Operation.RequestUserCertification:
                    await ExamineEditUserCertificationMainAsync(entry as UserCertification, examine as UserCertificationMain);
                    break;
                case Operation.EditVideoMain:
                    await ExamineEditVideoMainAsync(entry as Video, examine as ExamineMain);
                    break;
                case Operation.EditVideoRelevanes:
                    await ExamineEditVideoRelevancesAsync(entry as Video, examine as VideoRelevances);
                    break;
                case Operation.EditVideoMainPage:
                    await ExamineEditVideoMainPageAsync(entry as Video, examine as string);
                    break;
                case Operation.EditVideoImages:
                    await ExamineEditVideoImagesAsync(entry as Video, examine as VideoImages);
                    break;
                case Operation.EstablishWebsite:
                    await ExamineEstablishWebsiteAsync(entry as Entry, examine as EntryWebsiteExamineModel);
                    break;
            }
        }

        #region 词条
        public async Task ExamineEstablishMainAsync(Entry entry, ExamineMain examine)
        {
            //更新数据
            _entryService.UpdateEntryDataMain(entry, examine);
            MarkSubmittedFields(entry, examine);
            //保存
            _ = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);
        }

        public async Task ExamineEstablishAddInforAsync(Entry entry, EntryAddInfor examine)
        {
            //更新数据
            await _entryService.UpdateEntryDataAddInforAsync(entry, examine);
            //保存
            entry = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);

            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //反向关联
            foreach (var item in examine.Staffs)
            {
                if (item.IsDelete == false)
                {
                    var temp = await _entryRepository.GetAll()
                        .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                        .FirstOrDefaultAsync(s => s.Id == item.StaffId);

                    if (temp != null && temp.EntryRelationFromEntryNavigation.Any(s => s.ToEntry == entry.Id) == false)
                    {
                        //补全审核记录
                        //创建审核数据模型
                        var examinedModel = new EntryRelevances();

                        examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                        {
                            DisplayName = entry.Id.ToString(),
                            DisplayValue = entry.Name,
                            IsDelete = false,
                            Type = RelevancesType.Entry,
                        });
                        var resulte = "";
                        using (TextWriter text = new StringWriter())
                        {
                            var serializer = new JsonSerializer();
                            serializer.Serialize(text, examinedModel);
                            resulte = text.ToString();
                        }

                        await ApplyEditRecordToObject(temp, examinedModel, Operation.EstablishRelevances);
                        await UniversalEditExaminedAsync(temp, admin, true, resulte, Operation.EstablishRelevances, "自动关联词条");
                    }
                }
            }

        }

        public async Task ExamineEstablishImagesAsync(Entry entry, EntryImages examine)
        {
            //更新数据
            _entryService.UpdateEntryDataImages(entry, examine);
            //保存
            _ = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);

        }

        public async Task ExamineEstablishRelevancesAsync(Entry entry, EntryRelevances examine)
        {
            //更新数据
            await _entryService.UpdateEntryDataRelevances(entry, examine);
            _ = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);

            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //反向关联 词条
            foreach (var item in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Entry))
            {
                //查找关联词条
                var temp = await _entryRepository.GetAll()
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                    .FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                if (temp != null && temp.EntryRelationFromEntryNavigation.Any(s => s.ToEntry == entry.Id) == false
                    && (entry.Type == EntryType.Staff && temp.Type == EntryType.Game) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new EntryRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = entry.Id.ToString(),
                        DisplayValue = entry.Name,
                        IsDelete = false,
                        Type = RelevancesType.Entry,
                    });
                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EstablishRelevances);
                    await UniversalEditExaminedAsync(temp, admin, true, resulte, Operation.EstablishRelevances, "自动反向关联");
                }


            }
            //反向关联 文章
            foreach (var item in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Article))
            {
                //查找关联词条
                var temp = await _articleRepository.GetAll().Include(s => s.Entries).FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                if (temp != null && temp.Entries.Any(s => s.Id == entry.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new ArticleRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = entry.Id.ToString(),
                        DisplayValue = entry.Name,
                        IsDelete = false,
                        Type = RelevancesType.Entry,
                    });

                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EditArticleRelevanes);
                    await UniversalEditArticleExaminedAsync(temp, admin, true, resulte, Operation.EditArticleRelevanes, "自动反向关联");
                }


            }
            //反向关联 视频
            foreach (var item in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Video))
            {
                //查找关联词条
                var temp = await _videoRepository.GetAll().Include(s => s.Entries).FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                if (temp != null && temp.Entries.Any(s => s.Id == entry.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new VideoRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = entry.Id.ToString(),
                        DisplayValue = entry.Name,
                        IsDelete = false,
                        Type = RelevancesType.Entry,
                    });

                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EditVideoRelevanes);
                    await UniversalEditVideoExaminedAsync(temp, admin, true, resulte, Operation.EditVideoRelevanes, "自动反向关联");
                }


            }

        }

        public async Task ExamineEstablishTagsAsync(Entry entry, EntryTags examine)
        {
            //更新数据
            await _entryService.UpdateEntryDataTagsAsync(entry, examine);

            _ = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);

        }

        /// <summary>
        /// 显式提交的字段是覆盖命令：即使等于加载时的值，也必须参与本次写入。
        /// </summary>
        private void MarkSubmittedFields<T>(T entity, ExamineMain submitted) where T : class
        {
            var entry = _dbContext.Entry(entity);
            foreach (var item in submitted.Items)
            {
                if (entity is Tag && item.Key == "ParentTagId")
                {
                    foreach (var property in entry.Metadata.FindNavigation(nameof(Tag.ParentCodeNavigation)).ForeignKey.Properties)
                        entry.Property(property.Name).IsModified = true;
                }
                else
                {
                    entry.Property(item.Key).IsModified = true;
                }
            }
        }

        /// <summary>正文按整段覆盖，仅标记该列，保留其他分块的并发修改。</summary>
        private void MarkOverwrite<T>(T entity, string property) where T : class
            => _dbContext.Entry(entity).Property(property).IsModified = true;

        public async Task ExamineEstablishMainPageAsync(Entry entry, string examine)
        {
            //更新数据
            _entryService.UpdateEntryDataMainPage(entry, examine);
            MarkOverwrite(entry, nameof(Entry.MainPage));

            _ = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);

        }

        public async Task ExamineEstablishAudioAsync(Entry entry, EntryAudioExamineModel examine)
        {
            //更新数据
            _entryService.UpdateEntryDataAudio(entry, examine);
            //保存
            _ = await _entryRepository.UpdateAsync(entry);

            //更新完善度
            //await _perfectionService.UpdateEntryPerfectionResultAsync(entry.Id);

        }

        public async Task ExamineEstablishWebsiteAsync(Entry entry, EntryWebsiteExamineModel examine)
        {
            //更新数据
            _entryService.UpdateEntryDataWebsite(entry, examine);
            //保存
            _ = await _entryRepository.UpdateAsync(entry);

        }


        #endregion

        #region 文章
        public async Task ExamineEditArticleMainAsync(Article article, ExamineMain examine)
        {
            _articleService.UpdateArticleDataMain(article, examine);
            MarkSubmittedFields(article, examine);

            _ = await _articleRepository.UpdateAsync(article);
        }

        public async Task ExamineEditArticleRelevancesAsync(Article article, ArticleRelevances examine)
        {
            await _articleService.UpdateArticleDataRelevances(article, examine);
            _ = await _articleRepository.UpdateAsync(article);

            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examineAdminId);
            //反向关联 文章
            foreach (var item in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Article))
            {
                //查找关联文章
                var temp = await _articleRepository.GetAll()
                    .Include(s => s.ArticleRelationFromArticleNavigation).ThenInclude(s => s.ToArticleNavigation)
                    .FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                if (temp != null && temp.ArticleRelationFromArticleNavigation.Any(s => s.ToArticle == article.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new ArticleRelevances();

                    examinedModel.Relevances.Add(new  EditRecordRelevancesAloneModel
                    {
                        DisplayName = article.Id.ToString(),
                        DisplayValue = article.Name,
                        IsDelete = false,
                        Type = RelevancesType.Article,
                    });
                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EditArticleRelevanes);
                    await UniversalEditArticleExaminedAsync(temp, admin, true, resulte, Operation.EditArticleRelevanes, "自动反向关联");
                }


            }
            //反向关联 词条
            foreach (var item in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Entry))
            {
                //查找关联词条
                var temp = await _entryRepository.GetAll().Include(s => s.Articles).FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                if (temp != null && temp.Articles.Any(s => s.Id == article.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new EntryRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = article.Id.ToString(),
                        DisplayValue = article.Name,
                        IsDelete = false,
                        Type = RelevancesType.Article,
                    });

                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EstablishRelevances);
                    await UniversalEditExaminedAsync(temp, admin, true, resulte, Operation.EstablishRelevances, "自动反向关联");
                }


            }
            //反向关联 视频
            foreach (var item in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Video))
            {
                //查找关联词条
                var temp = await _videoRepository.GetAll().Include(s => s.Articles).FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                if (temp != null && temp.Articles.Any(s => s.Id == article.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new VideoRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = article.Id.ToString(),
                        DisplayValue = article.Name,
                        IsDelete = false,
                        Type = RelevancesType.Article,
                    });

                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EditVideoRelevanes);
                    await UniversalEditVideoExaminedAsync(temp, admin, true, resulte, Operation.EditVideoRelevanes, "自动反向关联");
                }


            }

        }

        public async Task ExamineEditArticleMainPageAsync(Article article, string examine)
        {
            _articleService.UpdateArticleDataMainPage(article, examine);

            MarkOverwrite(article, nameof(Article.MainPage));

            _ = await _articleRepository.UpdateAsync(article);
        }
        #endregion

        #region 标签
        public async Task ExamineEditTagMainAsync(Tag tag, ExamineMain examine)
        {
            await _tagService.UpdateTagDataMainAsync(tag, examine);
            MarkSubmittedFields(tag, examine);

            _ = await _tagRepository.UpdateAsync(tag);
        }

        public async Task ExamineEditTagChildTagsAsync(Tag tag, TagChildTags examine)
        {
            await _tagService.UpdateTagDataChildTagsAsync(tag, examine);

            _ = await _tagRepository.UpdateAsync(tag);
        }

        public async Task ExamineEditTagChildEntriesAsync(Tag tag, TagChildEntries examine)
        {
            await _tagService.UpdateTagDataChildEntriesAsync(tag, examine);

            _ = await _tagRepository.UpdateAsync(tag);
        }
        #endregion

        #region 消歧义页
        public async Task ExamineEditDisambigMainAsync(Disambig disambig, DisambigMain examine)
        {
            _disambigService.UpdateDisambigDataMain(disambig, examine);

            _ = await _disambigRepository.UpdateAsync(disambig);
        }

        public async Task ExamineEditDisambigRelevancesAsync(Disambig disambig, DisambigRelevances examine)
        {

            await _disambigService.UpdateDisambigDataRelevancesAsync(disambig, examine);

            _ = await _disambigRepository.UpdateAsync(disambig);
        }
        #endregion

        #region 用户

        public async Task ExamineEditUserMainAsync(ApplicationUser user, UserMain examine)
        {
            await _userService.UpdateUserDataMain(user, examine);

            _ = await _userRepository.UpdateAsync(user);
        }

        public async Task ExamineEditUserMainPageAsync(ApplicationUser user, string examine)
        {
            await _userService.UpdateUserDataMainPage(user, examine);

            MarkOverwrite(user, nameof(ApplicationUser.MainPageContext));

            _ = await _userRepository.UpdateAsync(user);
        }


        #endregion

        #region 周边

        public async Task ExamineEditPeripheryMainAsync(Periphery periphery, ExamineMain examine)
        {
            //更新数据
            _peripheryService.UpdatePeripheryDataMain(periphery, examine);
            MarkSubmittedFields(periphery, examine);
            //保存
            _ = await _peripheryRepository.UpdateAsync(periphery);
        }

        public async Task ExamineEditPeripheryImagesAsync(Periphery periphery, PeripheryImages examine)
        {
            //更新数据
            _peripheryService.UpdatePeripheryDataImages(periphery, examine);
            //保存
            _ = await _peripheryRepository.UpdateAsync(periphery);
        }

        public async Task ExamineEditPeripheryRelatedEntriesAsync(Periphery periphery, PeripheryRelatedEntries examine)
        {
            //更新数据
            await _peripheryService.UpdatePeripheryDataRelatedEntries(periphery, examine);
            //保存
            _ = await _peripheryRepository.UpdateAsync(periphery);

        }

        public async Task ExamineEditPeripheryRelatedPeripheriesAsync(Periphery periphery, PeripheryRelatedPeripheries examine)
        {
            //更新数据
            await _peripheryService.UpdatePeripheryDataRelatedPeripheriesAsync(periphery, examine);
            //保存
            _ = await _peripheryRepository.UpdateAsync(periphery);
        }

        #endregion

        #region 评论
        public async Task ExaminePublishCommentTextAsync(Comment comment, CommentText examine)
        {

            await _commentService.UpdateCommentDataMainAsync(comment, examine);
            //保存
            comment = await _commentRepository.UpdateAsync(comment);

            // 重新加载评论及关联数据（用于后续生成通知消息）
            comment = await _commentRepository.GetAll().AsNoTracking()
                .Include(s => s.Article)
                .Include(s => s.Entry)
                .Include(s => s.Periphery)
                .Include(s => s.Vote)
                .Include(s => s.Lottery)
                .Include(s => s.Video)
                .Include(s => s.UserSpaceCommentManager).ThenInclude(s => s.ApplicationUser)
                .Include(s => s.ParentCodeNavigation)
                .FirstOrDefaultAsync(s => s.Id == comment.Id);

            //获取发表评论的用户
            var user = await _userRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examine.PubulicUserId);
            //向归属者发送消息
            Message message = null;
            switch (examine.Type)
            {
                case CommentType.CommentArticle:
                    if (examine.PubulicUserId == comment.Article.CreateUserId)
                    {
                        break;
                    }
                    message = new Message
                    {
                        Title = user.UserName,
                        PostTime = DateTime.Now.ToCstTime(),
                        Image = user.PhotoPath,
                        // Rank = "系统",
                        Text = "在你的文章『" + (comment.Article.DisplayName ?? comment.Article.Name) + "』下回复了你『\n" + examine.Text + "\n』",
                        Link = "articles/index/" + comment.Article.Id,
                        LinkTitle = comment.Article.Name,
                        Type = MessageType.ArticleReply,
                        ApplicationUserId = comment.Article.CreateUserId,
                        AdditionalInfor = comment.Id.ToString()
                    };
                    break;
                case CommentType.CommentUser:
                    if (user.Id == comment.UserSpaceCommentManager.ApplicationUserId)
                    {
                        break;
                    }
                    message = new Message
                    {
                        Title = user.UserName,
                        PostTime = DateTime.Now.ToCstTime(),
                        Image = user.PhotoPath,
                        // Rank = "系统",
                        Text = "在你的空间下留言『\n" + examine.Text + "\n』",
                        Link = "space/index/" + comment.UserSpaceCommentManager.ApplicationUserId,
                        LinkTitle = comment.UserSpaceCommentManager.ApplicationUser.UserName,
                        Type = MessageType.SpaceReply,
                        ApplicationUserId = comment.UserSpaceCommentManager.ApplicationUserId,
                        AdditionalInfor = comment.Id.ToString()
                    };
                    break;
                case CommentType.ReplyComment:
                    if (user.Id == comment.ParentCodeNavigation.ApplicationUserId)
                    {
                        break;
                    }
                    message = new Message
                    {
                        Title = user.UserName,
                        PostTime = DateTime.Now.ToCstTime(),
                        Image = user.PhotoPath,
                        // Rank = "系统",
                        Text = "在主题『" + (comment.Article?.DisplayName ?? comment.Entry?.DisplayName ?? comment.Periphery?.DisplayName ?? comment.Vote?.DisplayName ?? comment.Lottery?.DisplayName ?? comment.UserSpaceCommentManager?.ApplicationUserId) + "』你的评论『" + _appHelper.GetStringAbbreviation(comment.ParentCodeNavigation.Text, 20) + "』下回复了你『\n" + examine.Text + "\n』",
                        Type = MessageType.CommentReply,
                        Link = comment.ArticleId != null ? $"articles/index/{comment.ArticleId}" : (comment.EntryId != null ? $"entries/index/{comment.EntryId}" : (comment.PeripheryId != null ? $"peripheries/index/{comment.PeripheryId}" : (comment.VoteId != null ? $"votes/index/{comment.VoteId}" : (comment.LotteryId != null ? $"lotteries/index/{comment.LotteryId}" : "")))),
                        ApplicationUserId = comment.ParentCodeNavigation.ApplicationUserId,
                        AdditionalInfor = comment.Id.ToString()
                    };
                    break;
            }
            if (message != null)
            {
                _ = await _messageRepository.InsertAsync(message);

            } //缓存评论数
            var tempCount = 0;
            switch (comment.Type)
            {
                case CommentType.CommentArticle:
                    tempCount = await _commentRepository.CountAsync(s => s.ArticleId == comment.ArticleId);
                    _ = await _articleRepository.GetAll().Where(s => s.Id == comment.ArticleId).ExecuteUpdateAsync(s => s.SetProperty(a => a.CommentCount, b => tempCount));
                    break;
                case CommentType.CommentEntries:
                    tempCount = await _commentRepository.CountAsync(s => s.EntryId == comment.EntryId);
                    _ = await _entryRepository.GetAll().Where(s => s.Id == comment.EntryId).ExecuteUpdateAsync(s => s.SetProperty(a => a.CommentCount, b => tempCount));
                    break;
                case CommentType.CommentPeriphery:
                    tempCount = await _commentRepository.CountAsync(s => s.PeripheryId == comment.PeripheryId);
                    _ = await _peripheryRepository.GetAll().Where(s => s.Id == comment.PeripheryId).ExecuteUpdateAsync(s => s.SetProperty(a => a.CommentCount, b => tempCount));
                    break;
                case CommentType.CommentVote:
                    tempCount = await _commentRepository.CountAsync(s => s.VoteId == comment.VoteId);
                    _ = await _voteRepository.GetAll().Where(s => s.Id == comment.VoteId).ExecuteUpdateAsync(s => s.SetProperty(a => a.CommentCount, b => tempCount));
                    break;
                case CommentType.CommentLottery:
                    tempCount = await _commentRepository.CountAsync(s => s.LotteryId == comment.LotteryId);
                    _ = await _lotteryRepository.GetAll().Where(s => s.Id == comment.LotteryId).ExecuteUpdateAsync(s => s.SetProperty(a => a.CommentCount, b => tempCount));
                    break;
                case CommentType.CommentVideo:
                    tempCount = await _commentRepository.CountAsync(s => s.VideoId == comment.VideoId);
                    _ = await _videoRepository.GetAll().Where(s => s.Id == comment.LotteryId).ExecuteUpdateAsync(s => s.SetProperty(a => a.CommentCount, b => tempCount));
                    break;
            }
        }
        #endregion

        #region 游玩记录

        public async Task ExamineEditPlayedGameMainAsync(PlayedGame playedGame, PlayedGameMain examine)
        {
            //更新数据
            _playedGameService.UpdatePlayedGameDataMain(playedGame, examine);
            //保存
            _ = await _playedGameRepository.UpdateAsync(playedGame);
        }


        #endregion

        #region 申请认证

        public async Task ExamineEditUserCertificationMainAsync(UserCertification userCertification, UserCertificationMain examine)
        {
            //更新数据
            await _userService.UpdateUserCertificationDataMain(userCertification, examine);
            //保存
            _ = await _userCertificationRepository.UpdateAsync(userCertification);
        }


        #endregion

        #region 视频
        public async Task ExamineEditVideoMainAsync(Video item, ExamineMain examine)
        {
            _videoService.UpdateMain(item, examine);
            MarkSubmittedFields(item, examine);

            _ = await _videoRepository.UpdateAsync(item);
        }

        public async Task ExamineEditVideoRelevancesAsync(Video item, VideoRelevances examine)
        {
            await _videoService.UpdateRelevances(item, examine);
            _ = await _videoRepository.UpdateAsync(item);

            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //反向关联 视频
            foreach (var infor in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Video))
            {
                //查找关联文章
                var temp = await _videoRepository.GetAll()
                    .Include(s => s.VideoRelationFromVideoNavigation).ThenInclude(s => s.ToVideoNavigation)
                    .FirstOrDefaultAsync(s => s.Id.ToString() == infor.DisplayName);
                if (temp != null && temp.VideoRelationFromVideoNavigation.Any(s => s.ToVideo == item.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new VideoRelevances();

                    examinedModel.Relevances.Add(new  EditRecordRelevancesAloneModel
                    {
                        DisplayName = item.Id.ToString(),
                        DisplayValue = item.Name,
                        IsDelete = false,
                        Type = RelevancesType.Video,
                    });
                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EditVideoRelevanes);
                    await UniversalEditVideoExaminedAsync(temp, admin, true, resulte, Operation.EditVideoRelevanes, "自动反向关联");
                }


            }
            //反向关联 词条
            foreach (var infor in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Entry))
            {
                //查找关联词条
                var temp = await _entryRepository.GetAll().Include(s => s.Videos).FirstOrDefaultAsync(s => s.Id.ToString() == infor.DisplayName);
                if (temp != null && temp.Videos.Any(s => s.Id == item.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new EntryRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = item.Id.ToString(),
                        DisplayValue = item.Name,
                        IsDelete = false,
                        Type = RelevancesType.Video,
                    });

                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EstablishRelevances);
                    await UniversalEditExaminedAsync(temp, admin, true, resulte, Operation.EstablishRelevances, "自动反向关联");
                }
            }
            //反向关联 词条
            foreach (var infor in examine.Relevances.Where(s => s.IsDelete == false && s.Type == RelevancesType.Article))
            {
                //查找关联词条
                var temp = await _articleRepository.GetAll().Include(s => s.Videos).FirstOrDefaultAsync(s => s.Id.ToString() == infor.DisplayName);
                if (temp != null && temp.Videos.Any(s => s.Id == item.Id) == false)
                {
                    //补全审核记录
                    //创建审核数据模型
                    var examinedModel = new ArticleRelevances();

                    examinedModel.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = item.Id.ToString(),
                        DisplayValue = item.Name,
                        IsDelete = false,
                        Type = RelevancesType.Video,
                    });

                    var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, examinedModel);
                        resulte = text.ToString();
                    }

                    await ApplyEditRecordToObject(temp, examinedModel, Operation.EditArticleRelevanes);
                    await UniversalEditArticleExaminedAsync(temp, admin, true, resulte, Operation.EditArticleRelevanes, "自动反向关联");
                }
            }
        }

        public async Task ExamineEditVideoMainPageAsync(Video item, string examine)
        {
            _videoService.UpdateMainPage(item, examine);

            MarkOverwrite(item, nameof(Video.MainPage));

            _ = await _videoRepository.UpdateAsync(item);
        }


        public async Task ExamineEditVideoImagesAsync(Video item, VideoImages examine)
        {
            //更新数据
            _videoService.UpdateImages(item, examine);
            //保存
            _ = await _videoRepository.UpdateAsync(item);

        }
        #endregion

        #region 收藏夹

        public async Task ExamineEditFavoriteFolderMainAsync(FavoriteFolder favoriteFolder, FavoriteFolderMain examine)
        {
            //更新数据
            _favoriteFolderService.UpdateMain(favoriteFolder, examine);
            //保存
            _ = await _favoriteFolderRepository.UpdateAsync(favoriteFolder);
        }


        #endregion

        #endregion

        #region 将审核记录添加到数据库

        public async Task<Examine> AddEditRecordAsync(object entry, ApplicationUser user, object examineData, Operation operation, string note, bool isAdmin, bool isCreating = false)
        {
            //序列化审核数据
            var resulte = "";
            if (operation == Operation.EstablishMainPage|| operation == Operation.EditArticleMainPage || operation == Operation.UserMainPage || operation == Operation.EditVideoMainPage)
            {
                resulte = examineData as string;
            }
            else
            {
                using TextWriter text = new StringWriter();
                var serializer = new JsonSerializer();
                serializer.Serialize(text, examineData);
                resulte = text.ToString();
            }

            //添加到数据库
            if (entry is Entry)
            {
                if (isCreating)
                {
                    return await UniversalEstablishExaminedAsync(entry as Entry, user, isAdmin, resulte, operation, note);
                }
                else
                {
                    return await UniversalEditExaminedAsync(entry as Entry, user, isAdmin, resulte, operation, note);
                }
            }
            else if (entry is Article)
            {
                if (isCreating)
                {
                    return await UniversalCreateArticleExaminedAsync(entry as Article, user, isAdmin, resulte, operation, note);
                }
                else
                {
                    return await UniversalEditArticleExaminedAsync(entry as Article, user, isAdmin, resulte, operation, note);
                }
            }
            else if (entry is Tag)
            {
                if (isCreating)
                {
                    return await UniversalCreateTagExaminedAsync(entry as Tag, user, isAdmin, resulte, operation, note);
                }
                else
                {
                    return await UniversalEditTagExaminedAsync(entry as Tag, user, isAdmin, resulte, operation, note);
                }
            }
            else if (entry is Disambig)
            {
                if (isCreating)
                {
                    return await UniversalCreateDisambigExaminedAsync(entry as Disambig, user, isAdmin, resulte, operation, note);
                }
                else
                {
                    return await UniversalEditDisambigExaminedAsync(entry as Disambig, user, isAdmin, resulte, operation, note);
                }
            }
            else if (entry is ApplicationUser)
            {
                return await UniversalEditUserExaminedAsync(entry as ApplicationUser, isAdmin, resulte, operation, note);
            }
            else if (entry is Periphery)
            {
                if (isCreating)
                {
                    return await UniversalCreatePeripheryExaminedAsync(entry as Periphery, user, isAdmin, resulte, operation, note);
                }
                else
                {
                    return await UniversalEditPeripheryExaminedAsync(entry as Periphery, user, isAdmin, resulte, operation, note);
                }
            }
            else if (entry is Comment)
            {
                return await UniversalCommentExaminedAsync(entry as Comment, user, isAdmin, resulte, operation, note);
            }
            else if (entry is PlayedGame)
            {
                return await UniversalEditPlayedGameExaminedAsync(entry as PlayedGame, user, isAdmin, resulte, operation, note);
            }
            else if (entry is FavoriteFolder)
            {
                return await UniversalEditFavoriteFolderExaminedAsync(entry as FavoriteFolder, user, isAdmin, resulte, operation, note);
            }
            else if (entry is UserCertification)
            {
                return await UniversalEditUserCertificationExaminedAsync( user, isAdmin, resulte, operation, note);
            }
            else if (entry is Video)
            {
                if (isCreating)
                {
                    return await UniversalCreateVideoExaminedAsync(entry as Video, user, isAdmin, resulte, operation, note);
                }
                else
                {
                    return await UniversalEditVideoExaminedAsync(entry as Video, user, isAdmin, resulte, operation, note);
                }
            }
            else
            {
                throw new Exception("不支持的类型");
            }
        }

        private async Task<Examine> UpdatePendingRecordAsync(Examine examine, string context)
        {
            if (_dbContext.RecordReadDepth > 0)
                throw new InvalidOperationException("审核预览和历史回放不能保存数据。");

            var applyTime = DateTime.Now.ToCstTime();
            // 查询之后可能已被审核；状态检查必须与内容更新在同一条 SQL 中执行。
            var count = await _dbContext.Examines.Where(e => e.Id == examine.Id && e.IsPassed == null)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(e => e.Context, context)
                    .SetProperty(e => e.ApplyTime, applyTime));
            if (count == 0)
                throw new InvalidOperationException("该记录已经被审核，不能修改审核状态");

            examine.Context = context;
            examine.ApplyTime = applyTime;
            var tracked = _dbContext.Entry(examine);
            if (tracked.State != EntityState.Detached)
            {
                // ExecuteUpdate 不同步跟踪器，后续 SaveChanges 不能再次无条件写入这两列。
                tracked.Property(e => e.Context).OriginalValue = context;
                tracked.Property(e => e.Context).IsModified = false;
                tracked.Property(e => e.ApplyTime).OriginalValue = applyTime;
                tracked.Property(e => e.ApplyTime).IsModified = false;
            }
            return examine;
        }

        public async Task<Examine> UniversalEditExaminedAsync(Entry entry, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                 examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    EntryId = entry.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PassedAdminName = user.UserName,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await _examineRepository.FirstOrDefaultAsync(s => s.EntryId == entry.Id && s.ApplicationUserId == user.Id && s.Operation == operation && s.IsPassed == null);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        EntryId = entry.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                        Note = note
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }


            //log
            _logger.LogInformation("{User}({Id})对 词条 - {Entry}({Id}) 进行{Operation}操作{Admin}", user.UserName, user.Id, entry.Name, entry.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEstablishExaminedAsync(Entry entry, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    EntryId = entry.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            else
            {
                //根据词条Id查找前置审核
                long? examineId = null;
                if (operation != Operation.EstablishMain)
                {
                    var examine_1 = await GetUserEntryActiveExamineAsync(entry.Id, user.Id, Operation.EstablishMain);
                    if (examine_1 == null)
                    {
                        throw new Exception("前置审核不存在");
                    }
                    examineId = examine_1.Id;
                }

                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    EntryId = entry.Id,
                    PassedTime = null,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PrepositionExamineId = examineId,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            //log
            _logger.LogInformation("{User}({Id})创建词条({EntryId})，当前进行编辑{Operation}操作{Admin}", user.UserName, user.Id, entry.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditArticleExaminedAsync(Article article, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    ArticleId = article.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await _examineRepository.FirstOrDefaultAsync(s => s.ArticleId == article.Id && s.ApplicationUserId == user.Id && s.Operation == operation && s.IsPassed == null);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        ArticleId = article.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }
            //log
            _logger.LogInformation("{User}({Id})对 文章 - {Entry}({Id}) 进行{Operation}操作{Admin}", user.UserName, user.Id, article.Name, article.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalCreateArticleExaminedAsync(Article article, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    ArticleId = article.Id,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            else
            {
                //根据文章Id查找前置审核
                long? examineId = null;
                if (operation != Operation.EditArticleMain)
                {
                    var examine_1 = await GetUserArticleActiveExamineAsync(article.Id, user.Id, Operation.EditArticleMain);
                    if (examine_1 == null)
                    {
                        throw new Exception("前置审核不存在");
                    }
                    examineId = examine_1.Id;
                }

                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    ArticleId = article.Id,
                    PassedTime = null,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PrepositionExamineId = examineId,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }

            //log
            _logger.LogInformation("{User}({Id})创建文章({EntryId})，当前进行编辑{Operation}操作{Admin}", user.UserName, user.Id, article.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalCreateTagExaminedAsync(Tag tag, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                 examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    TagId = tag.Id,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            else
            {
                //根据文章Id查找前置审核
                long? examineId = null;
                if (operation != Operation.EditTagMain)
                {
                    var examine_1 = await GetUserTagActiveExamineAsync(tag.Id, user.Id, Operation.EditTagMain);
                    if (examine_1 == null)
                    {
                        throw new Exception("前置审核不存在");
                    }
                    examineId = examine_1.Id;
                }

                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    TagId = tag.Id,
                    PassedTime = null,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PrepositionExamineId = examineId,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            //log
            _logger.LogInformation("{User}({Id})创建标签({EntryId})，当前进行编辑{Operation}操作{Admin}", user.UserName, user.Id, tag.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditTagExaminedAsync(Tag tag, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                 examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    TagId = tag.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserTagActiveExamineAsync(tag.Id, user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        TagId = tag.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }

            //log
            _logger.LogInformation("{User}({Id})对 标签 - {Entry}({Id}) 进行{Operation}操作{Admin}", user.UserName, user.Id, tag.Name, tag.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }


        public async Task<Examine> UniversalCreateDisambigExaminedAsync(Disambig disambig, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    DisambigId = disambig.Id,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            else
            {
                //根据文章Id查找前置审核
                long? examineId = null;
                if (operation != Operation.DisambigMain)
                {
                    var examine_1 = await GetUserDisambigActiveExamineAsync(disambig.Id, user.Id, Operation.DisambigMain);
                    if (examine_1 == null)
                    {
                        throw new Exception("前置审核不存在");
                    }
                    examineId = examine_1.Id;
                }

                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    DisambigId = disambig.Id,
                    PassedTime = null,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PrepositionExamineId = examineId,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            //log
            _logger.LogInformation("{User}({Id})创建消歧义页({EntryId})，当前进行编辑{Operation}操作{Admin}", user.UserName, user.Id, disambig.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");


            return examine;
        }

        public async Task<Examine> UniversalEditDisambigExaminedAsync(Disambig disambig, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    DisambigId = disambig.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserDisambigActiveExamineAsync(disambig.Id, user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        DisambigId = disambig.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }

            //log
            _logger.LogInformation("{User}({Id})对 消歧义页 - {Entry}({Id}) 进行{Operation}操作{Admin}", user.UserName, user.Id, disambig.Name, disambig.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditUserExaminedAsync(ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserInforActiveExamineAsync(user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                        Note = note
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }

            //log
            _logger.LogInformation("{User}({Id})对个人资料进行{Operation}操作{Admin}", user.UserName, user.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalCreatePeripheryExaminedAsync(Periphery periphery, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PeripheryId = periphery.Id,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            else
            {
                //根据文章Id查找前置审核
                long? examineId = null;
                if (operation != Operation.EditPeripheryMain)
                {
                    var examine_1 = await GetUserPeripheryActiveExamineAsync(periphery.Id, user.Id, Operation.EditPeripheryMain);
                    if (examine_1 == null)
                    {
                        throw new Exception("前置审核不存在");
                    }
                    examineId = examine_1.Id;
                }

                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    PeripheryId = periphery.Id,
                    PassedTime = null,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PrepositionExamineId = examineId,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            //log
            _logger.LogInformation("{User}({Id})创建周边({EntryId})，当前进行编辑{Operation}操作{Admin}", user.UserName, user.Id, periphery.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditPeripheryExaminedAsync(Periphery periphery, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    PeripheryId = periphery.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserPeripheryActiveExamineAsync(periphery.Id, user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        PeripheryId = periphery.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }


            //log
            _logger.LogInformation("{User}({Id})对 周边 - {Entry}({Id}) 进行{Operation}操作{Admin}", user.UserName, user.Id, periphery.Name, periphery.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalCommentExaminedAsync(Comment comment, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    CommentId = comment.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                 examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    PassedTime = null,
                    CommentId = comment.Id,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                //添加到审核列表
                examine = await _examineRepository.InsertAsync(examine);
            }
            //log
            _logger.LogInformation("{User}({Id})发表评论({EntryId}) {Admin}", user.UserName, user.Id, comment.Id, isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditPlayedGameExaminedAsync(PlayedGame playedGame, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    PlayedGameId = playedGame.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserPlayedGameActiveExamineAsync(playedGame.Id, user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        PlayedGameId = playedGame.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                        Note = note
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }
            //log
            _logger.LogInformation("{User}({Id})编辑游玩记录({EntryId}) {Admin}", user.UserName, user.Id, playedGame.Id,isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditUserCertificationExaminedAsync( ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserUserCertificationActiveExamineAsync(user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                        Note = note
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }
            //log
            _logger.LogInformation("{User}({Id})申请用户认证 {Admin}", user.UserName, user.Id, isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalCreateVideoExaminedAsync(Video video, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    VideoId = video.Id,
                    PassedAdminName = user.UserName,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            else
            {
                //根据文章Id查找前置审核
                long? examineId = null;
                if (operation != Operation.EditVideoMain)
                {
                    var examine_1 = await GetUserVideoActiveExamineAsync(video.Id, user.Id, Operation.EditVideoMain);
                    if (examine_1 == null)
                    {
                        throw new Exception("前置审核不存在");
                    }
                    examineId = examine_1.Id;
                }

                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = null,
                    VideoId = video.Id,
                    PassedTime = null,
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    PrepositionExamineId = examineId,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);

            }
            //log
            _logger.LogInformation("{User}({Id})创建视频({EntryId})，当前进行编辑{Operation}操作{Admin}", user.UserName, user.Id, video.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditVideoExaminedAsync(Video video, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    VideoId = video.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await _examineRepository.FirstOrDefaultAsync(s => s.VideoId == video.Id && s.ApplicationUserId == user.Id && s.Operation == operation && s.IsPassed == null);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        VideoId = video.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }


            //log
            _logger.LogInformation("{User}({Id})对 视频 - {Entry}({Id}) 进行{Operation}操作{Admin}", user.UserName, user.Id, video.Name, video.Id, operation.GetDisplayName(), isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        public async Task<Examine> UniversalEditFavoriteFolderExaminedAsync(FavoriteFolder favoriteFolder, ApplicationUser user, bool isAdmin, string examineStr, Operation operation, string note)
        {
            Examine examine = null;
            if (isAdmin)
            {
                //添加到审核列表
                examine = new Examine
                {
                    Operation = operation,
                    Context = examineStr,
                    IsPassed = true,
                    PassedAdminName = user.UserName,
                    FavoriteFolderId = favoriteFolder.Id,
                    PassedTime = DateTime.Now.ToCstTime(),
                    ApplyTime = DateTime.Now.ToCstTime(),
                    ApplicationUserId = user.Id,
                    Note = note
                };
                examine = await _examineRepository.InsertAsync(examine);
            }
            else
            {
                //查找是否在之前有审核
                //获取审核记录
                examine = await GetUserFavoriteFolderActiveExamineAsync(favoriteFolder.Id, user.Id, operation);
                if (examine != null)
                {
                    examine = await UpdatePendingRecordAsync(examine, examineStr);
                }
                else
                {
                    examine = new Examine
                    {
                        Operation = operation,
                        Context = examineStr,
                        IsPassed = null,
                        PassedTime = null,
                        FavoriteFolderId = favoriteFolder.Id,
                        ApplyTime = DateTime.Now.ToCstTime(),
                        ApplicationUserId = user.Id,
                        Note = note
                    };
                    //添加到审核列表
                    examine = await _examineRepository.InsertAsync(examine);
                }
            }
            //log
            _logger.LogInformation("{User}({Id})编辑收藏夹({EntryId}) {Admin}", user.UserName, user.Id, favoriteFolder.Id, isAdmin ? "(管理员身份忽略审核)" : "");

            return examine;
        }

        #endregion

        #region 创建新模型数据

        public async Task<Entry> AddNewEntryExaminesAsync(Entry model, ApplicationUser user, string note)
        {
            var examines = _entryService.ExaminesCompletion(new Entry(), model, isCreating: true);

            if (examines.Any(s => s.Value == Operation.EstablishMain) == false)
            {
                throw new Exception("无法获取主要信息审核记录，请联系管理员");
            }
            var entry = new Entry();

            entry = await _entryRepository.InsertAsync(entry);

            examines = examines.OrderBy(s => s.Value).ToList();
            foreach (var item in examines)
            {

                var resulte = "";
                if (item.Value == Operation.EstablishMainPage)
                {
                    resulte = item.Key as string;
                }
                else
                {
                    using TextWriter text = new StringWriter();
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }

                if (_userService.CheckCurrentUserRole( "Editor") == true)
                {
                    switch (item.Value)
                    {
                        case Operation.EstablishMain:
                            await ExamineEstablishMainAsync(entry, item.Key as ExamineMain);
                            break;
                        case Operation.EstablishAddInfor:
                            await ExamineEstablishAddInforAsync(entry, item.Key as EntryAddInfor);
                            break;
                        case Operation.EstablishMainPage:
                            await ExamineEstablishMainPageAsync(entry, item.Key as string);
                            break;
                        case Operation.EstablishImages:
                            await ExamineEstablishImagesAsync(entry, item.Key as EntryImages);
                            break;
                        case Operation.EstablishRelevances:
                            await ExamineEstablishRelevancesAsync(entry, item.Key as EntryRelevances);
                            break;
                        case Operation.EstablishTags:
                            await ExamineEstablishTagsAsync(entry, item.Key as EntryTags);
                            break;
                        case Operation.EstablishAudio:
                            await ExamineEstablishAudioAsync(entry, item.Key as EntryAudioExamineModel);
                            break;
                        case Operation.EstablishWebsite:
                            await ExamineEstablishWebsiteAsync(entry, item.Key as EntryWebsiteExamineModel);
                            break;
                        default:
                            throw new Exception("不支持的类型");
                    }

                    _ = await UniversalEstablishExaminedAsync(entry, user, true, resulte, item.Value, note);
                }
                else
                {
                    _ = await UniversalEstablishExaminedAsync(entry, user, false, resulte, item.Value, note);
                }
            }

            //更新用户积分
            await _userService.UpdateUserIntegral(user);

            return entry;
        }

        public async Task<Article> AddNewArticleExaminesAsync(Article model, ApplicationUser user, string note)
        {
            var examines = _articleService.ExaminesCompletion(new Article(), model, isCreating: true);

            if (examines.Any(s => s.Value == Operation.EditArticleMain) == false)
            {
                throw new Exception("无法获取主要信息审核记录，请联系管理员");
            }
            var article = new Article();

            article = await _articleRepository.InsertAsync(article);
            article.CreateUser = user;
            article.CreateTime = model.CreateTime;

            examines = examines.OrderBy(s => s.Value).ToList();
            foreach (var item in examines)
            {

                var resulte = "";
                if (item.Value == Operation.EditArticleMainPage)
                {
                    resulte = item.Key as string;
                }
                else
                {
                    using TextWriter text = new StringWriter();
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }

                if (_userService.CheckCurrentUserRole( "Editor") == true)
                {
                    switch (item.Value)
                    {
                        case Operation.EditArticleMain:
                            await ExamineEditArticleMainAsync(article, item.Key as ExamineMain);
                            break;
                        case Operation.EditArticleMainPage:
                            await ExamineEditArticleMainPageAsync(article, item.Key as string);
                            break;
                        case Operation.EditArticleRelevanes:
                            await ExamineEditArticleRelevancesAsync(article, item.Key as ArticleRelevances);
                            break;

                        default:
                            throw new Exception("不支持的类型");
                    }

                    _ = await UniversalCreateArticleExaminedAsync(article, user, true, resulte, item.Value, note);
                }
                else
                {
                    _ = await UniversalCreateArticleExaminedAsync(article, user, false, resulte, item.Value, note);
                }
            }
            //更新用户积分
            await _userService.UpdateUserIntegral(user);

            return article;
        }

        public async Task<Periphery> AddNewPeripheryExaminesAsync(Periphery model, ApplicationUser user, string note)
        {
            var examines = _peripheryService.ExaminesCompletion(new Periphery(), model, isCreating: true);

            if (examines.Any(s => s.Value == Operation.EditPeripheryMain) == false)
            {
                throw new Exception("无法获取主要信息审核记录，请联系管理员");
            }
            var periphery = new Periphery();

            periphery = await _peripheryRepository.InsertAsync(periphery);

            examines = examines.OrderBy(s => s.Value).ToList();
            foreach (var item in examines)
            {

                var resulte = "";
                using (TextWriter text = new StringWriter())
                {
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }


                if (_userService.CheckCurrentUserRole( "Editor") == true)
                {
                    switch (item.Value)
                    {
                        case Operation.EditPeripheryMain:
                            await ExamineEditPeripheryMainAsync(periphery, item.Key as ExamineMain);
                            break;
                        case Operation.EditPeripheryImages:
                            await ExamineEditPeripheryImagesAsync(periphery, item.Key as PeripheryImages);
                            break;
                        case Operation.EditPeripheryRelatedEntries:
                            await ExamineEditPeripheryRelatedEntriesAsync(periphery, item.Key as PeripheryRelatedEntries);
                            break;
                        case Operation.EditPeripheryRelatedPeripheries:
                            await ExamineEditPeripheryRelatedPeripheriesAsync(periphery, item.Key as PeripheryRelatedPeripheries);
                            break;

                        default:
                            throw new Exception("不支持的类型");
                    }

                    _ = await UniversalCreatePeripheryExaminedAsync(periphery, user, true, resulte, item.Value, note);
                }
                else
                {
                    _ = await UniversalCreatePeripheryExaminedAsync(periphery, user, false, resulte, item.Value, note);
                }
            }
            //更新用户积分
            await _userService.UpdateUserIntegral(user);

            return periphery;
        }

        public async Task<Tag> AddNewTagExaminesAsync(Tag model, ApplicationUser user, string note)
        {
            var examines = _tagService.ExaminesCompletion(new Tag(), model, isCreating: true);

            if (examines.Any(s => s.Value == Operation.EditTagMain) == false)
            {
                throw new Exception("无法获取主要信息审核记录，请联系管理员");
            }
            var tag = new Tag();

            tag = await _tagRepository.InsertAsync(tag);

            examines = examines.OrderBy(s => s.Value).ToList();
            foreach (var item in examines)
            {

                var resulte = "";
                using (TextWriter text = new StringWriter())
                {
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }


                if (_userService.CheckCurrentUserRole( "Editor") == true)
                {
                    switch (item.Value)
                    {
                        case Operation.EditTagMain:
                            await ExamineEditTagMainAsync(tag, item.Key as ExamineMain);
                            break;
                        case Operation.EditTagChildEntries:
                            await ExamineEditTagChildEntriesAsync(tag, item.Key as TagChildEntries);
                            break;
                        case Operation.EditTagChildTags:
                            await ExamineEditTagChildTagsAsync(tag, item.Key as TagChildTags);
                            break;

                        default:
                            throw new Exception("不支持的类型");
                    }

                    _ = await UniversalCreateTagExaminedAsync(tag, user, true, resulte, item.Value, note);
                }
                else
                {
                    _ = await UniversalCreateTagExaminedAsync(tag, user, false, resulte, item.Value, note);
                }
            }
            //更新用户积分
            await _userService.UpdateUserIntegral(user);

            return tag;
        }

        public async Task<Video> AddNewVideoExaminesAsync(Video model, ApplicationUser user, string note)
        {
            var examines = _videoService.ExaminesCompletion(new Video(), model, isCreating: true);

            if (examines.Any(s => s.Value == Operation.EditVideoMain) == false)
            {
                throw new Exception("无法获取主要信息审核记录，请联系管理员");
            }
            var video = new Video();

            video = await _videoRepository.InsertAsync(video);
            video.CreateUser = user;
            video.CreateTime = model.CreateTime;

            examines = examines.OrderBy(s => s.Value).ToList();
            foreach (var item in examines)
            {

                var resulte = "";
                if (item.Value == Operation.EditVideoMainPage)
                {
                    resulte = item.Key as string;
                }
                else
                {
                    using TextWriter text = new StringWriter();
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }

                if (_userService.CheckCurrentUserRole( "Editor") == true)
                {
                    switch (item.Value)
                    {
                        case Operation.EditVideoMain:
                            await ExamineEditVideoMainAsync(video, item.Key as ExamineMain);
                            break;
                        case Operation.EditVideoMainPage:
                            await ExamineEditVideoMainPageAsync(video, item.Key as string);
                            break;
                        case Operation.EditVideoRelevanes:
                            await ExamineEditVideoRelevancesAsync(video, item.Key as VideoRelevances);
                            break;
                        case Operation.EditVideoImages:
                            await ExamineEditVideoImagesAsync(video, item.Key as VideoImages);
                            break;
                        default:
                            throw new Exception("不支持的类型");
                    }

                    _ = await UniversalCreateVideoExaminedAsync(video, user, true, resulte, item.Value, note);
                }
                else
                {
                    _ = await UniversalCreateVideoExaminedAsync(video, user, false, resulte, item.Value, note);
                }
            }
            //更新用户积分
            await _userService.UpdateUserIntegral(user);

            return video;
        }


        #endregion

        #region 获取用户待审核记录
        public async Task<Examine> GetUserEntryActiveExamineAsync(int entryId, string userId, Operation operation)
        {
            return await _examineRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.EntryId == entryId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserArticleActiveExamineAsync(long articleId, string userId, Operation operation)
        {
            return await _examineRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.ArticleId == articleId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserTagActiveExamineAsync(int tagId, string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s => s.TagId == tagId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserInforActiveExamineAsync(string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s => s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserDisambigActiveExamineAsync(int disambigId, string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s => s.DisambigId == disambigId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserPeripheryActiveExamineAsync(long peripheryId, string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s => s.PeripheryId == peripheryId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserPlayedGameActiveExamineAsync(long peripheryId, string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s => s.PlayedGameId == peripheryId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserUserCertificationActiveExamineAsync( string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s =>s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserVideoActiveExamineAsync(long videoId, string userId, Operation operation)
        {
            return await _examineRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.VideoId == videoId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        public async Task<Examine> GetUserFavoriteFolderActiveExamineAsync(long peripheryId, string userId, Operation operation)
        {
            return await _examineRepository.FirstOrDefaultAsync(s => s.FavoriteFolderId == peripheryId && s.ApplicationUserId == userId && s.Operation == operation && s.IsPassed == null);
        }

        #endregion

        #region 迁移审核记录

        /// <summary>
        /// 迁移词条审核数据 附加信息 Staff部分
        /// </summary>
        /// <returns></returns>
        public async Task ReplaceEditEntryStaffExamineContext()
        {
            EntryAddInfor oldExamineModel = null;
            EntryAddInfor newExamineModel = null;
            //获取要替换的所有审核记录ID
            var ids = await _examineRepository.GetAll().AsNoTracking()
                .Where(s => s.Operation == Operation.EstablishAddInfor && s.Version != ExamineVersion.V1_2).Select(s => s.Id).ToListAsync();

            //遍历列表 依次替换
            foreach (var id in ids)
            {
                var examine = await _examineRepository.GetAll().Include(s => s.Entry).FirstOrDefaultAsync(s => s.Id == id);
                if (examine != null)
                {
                    //反序列化旧数据模型                   
                    using (TextReader str = new StringReader(examine.Context))
                    {
                        var serializer = new JsonSerializer();
                        oldExamineModel = (EntryAddInfor)serializer.Deserialize(str, typeof(EntryAddInfor));
                    }

                    newExamineModel = new EntryAddInfor();

                    //遍历对应复制

                    //处理Staff
                    foreach (var item in oldExamineModel.Information.Where(s=>s.Modifier=="STAFF"))
                    {

                        var entry = await _entryRepository.FirstOrDefaultAsync(s => s.Name == item.DisplayValue&&(s.Type== EntryType.ProductionGroup||s.Type== EntryType.Staff));

                        var temp = new EntryStaffExamineModel();
                        if(entry==null)
                        {
                            temp.Name = item.DisplayValue;
                        }
                        else
                        {
                            temp.StaffId = entry.Id;
                        }

                        foreach (var infor in item.Additional.Where(s=>s.IsDelete==false))
                        {
                            if(infor.DisplayName== "职位（官方称呼）")
                            {
                                temp.PositionOfficial = infor.DisplayValue;
                            }
                            else if (infor.DisplayName == "职位（通用）")
                            {
                                temp.PositionGeneral = (PositionGeneralType)Enum.Parse(typeof(PositionGeneralType), infor.DisplayValue);
                            }
                            else if (infor.DisplayName == "隶属组织")
                            {
                                temp.SubordinateOrganization = infor.DisplayValue;
                            }
                            else if (infor.DisplayName == "子项目")
                            {
                                temp.Modifier = infor.DisplayValue;
                            }
                        }

                        if(string.IsNullOrWhiteSpace(temp.PositionOfficial))
                        {
                            temp.PositionOfficial = item.DisplayName;
                        }

                        newExamineModel.Staffs.Add(temp);
                    }

                    //处理发行商
                    await SetStaffsFromString(newExamineModel, oldExamineModel.Information.FirstOrDefault(s => s.Modifier == "基本信息" && s.DisplayName == "发行商")?.DisplayValue, PositionGeneralType.Publisher);
                    await SetStaffsFromString(newExamineModel, oldExamineModel.Information.FirstOrDefault(s => s.Modifier == "基本信息" && s.DisplayName == "制作组")?.DisplayValue, PositionGeneralType.ProductionGroup);
                    await SetStaffsFromString(newExamineModel, oldExamineModel.Information.FirstOrDefault(s => s.Modifier == "基本信息" && s.DisplayName == "声优")?.DisplayValue, PositionGeneralType.CV);

                    //删除旧数据
                   oldExamineModel.Information.RemoveAll(s => s.Modifier == "STAFF" || s.DisplayName == "发行商" || s.DisplayName == "制作组" || s.DisplayName == "声优");
                    //复制其他信息
                    newExamineModel.Information = oldExamineModel.Information;
                   //序列化新数据模型
                   var resulte = "";
                    using (TextWriter text = new StringWriter())
                    {
                        var serializer = new JsonSerializer();
                        serializer.Serialize(text, newExamineModel);
                        resulte = text.ToString();
                    }

                    //保存
                    if (newExamineModel.Staffs.Count != 0)
                    {
                        examine.Note += "\n" + DateTime.Now.ToCstTime().ToString("yyyy年MM月dd日 HH:mm") + " 迁移词条附加信息Staff部分编辑记录";
                    }

                    _logger.LogInformation("迁移词条 - {Name}({Id}) 附加信息Staff部分编辑记录(Id:{Examine})", examine.Entry.Name, examine.Entry.Id,examine.Id);

                    examine.Version = ExamineVersion.V1_2;
                    examine.Context = resulte;
                    _ = await _examineRepository.UpdateAsync(examine);
                }
            }
        }
        /// <summary>
        /// 迁移词条附加信息 Staff部分
        /// </summary>
        /// <returns></returns>
        public async Task ReplaceEntryStaff()
        {
            var entries = await _entryRepository.GetAll()
                .Where(s => s.Type == EntryType.Game || s.Type == EntryType.Role)
                .Where(s => s.Information.Any())
                .Include(s => s.Information).ThenInclude(s => s.Additional)
                .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                .ToListAsync();

            foreach (var entry in entries)
            {
                //处理Staff
                foreach (var item in entry.Information.Where(s => s.Modifier == "STAFF"))
                {

                    var staff = await _entryRepository.FirstOrDefaultAsync(s => s.Name == item.DisplayValue&&(s.Type== EntryType.ProductionGroup||s.Type== EntryType.Staff));

                    var temp = new EntryStaff
                    {
                        FromEntry = entry.Id,
                        FromEntryNavigation = entry
                    };
                    if (staff == null)
                    {
                        temp.Name = item.DisplayValue;
                    }
                    else
                    {
                        temp.ToEntry = staff.Id;
                        temp.ToEntryNavigation = staff;
                    }

                    foreach (var infor in item.Additional)
                    {
                        if (infor.DisplayName == "职位（官方称呼）")
                        {
                            temp.PositionOfficial = infor.DisplayValue;
                        }
                        else if (infor.DisplayName == "职位（通用）")
                        {
                            temp.PositionGeneral = (PositionGeneralType)Enum.Parse(typeof(PositionGeneralType), infor.DisplayValue);
                        }
                        else if (infor.DisplayName == "隶属组织")
                        {
                            temp.SubordinateOrganization = infor.DisplayValue;
                        }
                        else if (infor.DisplayName == "子项目")
                        {
                            temp.Modifier = infor.DisplayValue;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(temp.PositionOfficial))
                    {
                        temp.PositionOfficial = item.DisplayName;
                    }
                    if(temp.PositionGeneral== PositionGeneralType.Other)
                    {
                        temp.PositionGeneral = ToolHelper.GetGeneralType(temp.PositionOfficial);
                    }

                    entry.EntryStaffFromEntryNavigation.Add(temp);
                }

                //处理发行商
                await SetStaffsFromString(entry, entry.Information.FirstOrDefault(s =>s.Modifier=="基本信息"&& s.DisplayName == "发行商")?.DisplayValue, PositionGeneralType.Publisher);
                await SetStaffsFromString(entry, entry.Information.FirstOrDefault(s => s.Modifier == "基本信息" && s.DisplayName == "制作组")?.DisplayValue, PositionGeneralType.ProductionGroup);
                await SetStaffsFromString(entry, entry.Information.FirstOrDefault(s => s.Modifier == "基本信息" && s.DisplayName == "声优")?.DisplayValue, PositionGeneralType.CV);

                //删除旧数据
                var list = entry.Information.ToList();
                list.RemoveAll(s => s.Modifier == "STAFF" || s.DisplayName == "发行商" || s.DisplayName == "制作组" || s.DisplayName == "声优" || s.DisplayName == "昵称"||s.DisplayName== "昵称（官方称呼）");
                list.RemoveAll(s => s.Modifier == "基本信息" && s.DisplayName == "昵称");
                entry.Information = list;

                _ = await _entryRepository.UpdateAsync(entry);

                _logger.LogInformation("迁移词条 - {Name}({Id}) 附加信息Staff部分数据", entry.Name, entry.Id);
            }
        }
        /// <summary>
        /// 从字符串中设置Staff
        /// </summary>
        private async Task SetStaffsFromString(EntryAddInfor model, string text, PositionGeneralType type)
        {
            if (string.IsNullOrWhiteSpace(text) == false)
            {
                var publishers = text.Replace("，", ",").Replace("、", ",").Split(',');
                var publisherEntries = await _entryRepository.GetAll().Where(s => publishers.Contains(s.Name)).ToListAsync();
                foreach (var publisher in publishers)
                {
                    var publisherEntry = publisherEntries.FirstOrDefault(s => s.Name == publisher);
                    model.Staffs.Add(new EntryStaffExamineModel
                    {
                        IsDelete=false,
                        Name = publisherEntry == null ? publisher : null,
                        StaffId= publisherEntry?.Id,
                        PositionGeneral = type,
                        PositionOfficial = type.GetDisplayName()
                    });
                }

            }
        }

        /// <summary>
        /// 从字符串中设置Staff
        /// </summary>
        /// <param name="newEntry"></param>
        /// <param name="text"></param>
        /// <param name="type"></param>
        /// <returns></returns>
        private async Task SetStaffsFromString(Entry newEntry, string text, PositionGeneralType type)
        {
            if (string.IsNullOrWhiteSpace(text) == false)
            {
                var publishers = text.Replace("，", ",").Replace("、", ",").Split(',');
                var publisherEntries = await _entryRepository.GetAll().Where(s => publishers.Contains(s.Name)).ToListAsync();
                foreach (var publisher in publishers)
                {
                    var publisherEntry = publisherEntries.FirstOrDefault(s => s.Name == publisher);
                    newEntry.EntryStaffFromEntryNavigation.Add(new EntryStaff
                    {
                        Name = publisherEntry == null ? publisher : null,
                        ToEntry = publisherEntry?.Id,
                        ToEntryNavigation = publisherEntry,
                        PositionGeneral = type,
                        PositionOfficial=type.GetDisplayName()
                    });
                }

            }
        }
        #endregion

        #region 通过审核记录生成模型 用于对比编辑

        public async Task ExaminesCompletion()
        {
            //补全词条
            var entryIds = await _entryRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.Name) == false).OrderBy(s => s.Id).Select(s => s.Id).ToListAsync();
            foreach (var entryId in entryIds)
            {
                var entry = await _entryRepository.GetAll().AsNoTracking()
                 .Include(s => s.Outlinks)
                 .Include(s => s.Audio)
                 .Include(s => s.WebsiteAddInfor).ThenInclude(s=>s.Images)
                 .Include(s => s.Booking).ThenInclude(s => s.Goals)
                 .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.Information)
                 .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                 .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                 .Include(s => s.Articles)
                 .Include(s => s.Videos)
                 .Include(s => s.Information)
                 .Include(s => s.Tags)
                 .Include(s => s.Pictures)
                 .Include(s=>s.Releases)
                 .FirstOrDefaultAsync(s => s.Id == entryId);
                //获取通过审核记录叠加的旧模型
                var examineModel = await GenerateModelFromExamines(entry);
                //应用审核记录
                await ExaminesCompletionEntry(entry, examineModel as Entry);

            }
            //补全文章
            var articleIds = await _articleRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Id).ToListAsync();
            foreach (var articleId in articleIds)
            {
                var article = await _articleRepository.GetAll().AsNoTracking()
                 .Include(s => s.Outlinks)
                 .Include(s => s.ArticleRelationFromArticleNavigation).ThenInclude(s => s.ToArticleNavigation)
                 .Include(s => s.Entries)
                 .Include(s => s.Videos)
                 .FirstOrDefaultAsync(s => s.Id == articleId);
                //获取通过审核记录叠加的旧模型
                var examineModel = await GenerateModelFromExamines(article);
                //应用审核记录
                await ExaminesCompletionArticle(article, examineModel as Article);

            }
            //补全标签
            var tagIds = await _tagRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Id).ToListAsync();
            foreach (var tagId in tagIds)
            {
                var tag = await _tagRepository.GetAll().AsNoTracking()
                 .Include(s => s.Entries)
                 .Include(s => s.ParentCodeNavigation)
                 .Include(s => s.InverseParentCodeNavigation)
                 .FirstOrDefaultAsync(s => s.Id == tagId);
                //获取通过审核记录叠加的旧模型
                var examineModel = await GenerateModelFromExamines(tag);
                //应用审核记录
                await ExaminesCompletionTag(tag, examineModel as Tag);

            }

            //补全周边
            var peripheryIds = await _peripheryRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Id).ToListAsync();
            foreach (var peripheryId in peripheryIds)
            {
                var periphery = await _peripheryRepository.GetAll().AsNoTracking()
                 .Include(s => s.RelatedEntries)
                 .Include(s => s.PeripheryRelationFromPeripheryNavigation).ThenInclude(s => s.ToPeripheryNavigation)
                 .Include(s => s.Pictures)
                 .FirstOrDefaultAsync(s => s.Id == peripheryId);
                //获取通过审核记录叠加的旧模型
                var examineModel = await GenerateModelFromExamines(periphery);
                //应用审核记录
                await ExaminesCompletionPeriphery(periphery, examineModel as Periphery);

            }
            //补全视频
            var videoIds = await _videoRepository.GetAll().Where(s => string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Id).ToListAsync();
            foreach (var videoId in videoIds)
            {
                var video = await _videoRepository.GetAll().AsNoTracking()
                 .Include(s => s.Outlinks)
                 .Include(s => s.VideoRelationFromVideoNavigation).ThenInclude(s => s.ToVideoNavigation)
                 .Include(s => s.Entries)
                 .Include(s => s.Articles)
                  .Include(s => s.Pictures)
                 .FirstOrDefaultAsync(s => s.Id == videoId);
                //获取通过审核记录叠加的旧模型
                var examineModel = await GenerateModelFromExamines(video);
                //应用审核记录
                await ExaminesCompletionVideo(video, examineModel as Video);

            }
        }

        public async Task ExaminesCompletionEntry(Entry newEntry, Entry currentEntry)
        {
            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //将当前模型和新模型对比 获取差异审核 并补全
            var examines = _entryService.ExaminesCompletion(currentEntry, newEntry);
            if (examines.Count == 0)
            {
                return;
            }
            var entry = await _entryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == newEntry.Id);
            foreach (var item in examines)
            {
                var resulte = "";
                if (item.Value == Operation.EstablishMainPage)
                {
                    resulte = item.Key as string;
                }
                else
                {
                    using TextWriter text = new StringWriter();
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }

                await UniversalEditExaminedAsync(entry, admin, true, resulte, item.Value, "补全审核记录");
            }
        }

        public async Task ExaminesCompletionArticle(Article newArticle, Article currentArticle)
        {
            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //将当前模型和新模型对比 获取差异审核 并补全
            var examines = _articleService.ExaminesCompletion(currentArticle, newArticle);
            if (examines.Count == 0)
            {
                return;
            }
            var article = await _articleRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == newArticle.Id);
            foreach (var item in examines)
            {
                var resulte = "";
                if (item.Value == Operation.EditArticleMainPage)
                {
                    resulte = item.Key as string;
                }
                else
                {
                    using TextWriter text = new StringWriter();
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }

                await UniversalEditArticleExaminedAsync(article, admin, true, resulte, item.Value, "补全审核记录");
            }
        }

        private async Task ExaminesCompletionTag(Tag newTag, Tag currentTag)
        {
            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //将当前模型和新模型对比 获取差异审核 并补全
            var examines = _tagService.ExaminesCompletion(currentTag, newTag);
            if (examines.Count == 0)
            {
                return;
            }
            var tag = await _tagRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == newTag.Id);
            foreach (var item in examines)
            {
                var resulte = "";
                using (TextWriter text = new StringWriter())
                {
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }


                await UniversalEditTagExaminedAsync(tag, admin, true, resulte, item.Value, "补全审核记录");
            }
        }

        private async Task ExaminesCompletionPeriphery(Periphery newPeriphery, Periphery currentPeriphery)
        {
            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //将当前模型和新模型对比 获取差异审核 并补全
            var examines = _peripheryService.ExaminesCompletion(currentPeriphery, newPeriphery);
            if (examines.Count == 0)
            {
                return;
            }
            var periphery = await _peripheryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == newPeriphery.Id);
            foreach (var item in examines)
            {
                var resulte = "";
                using (TextWriter text = new StringWriter())
                {
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }


                await UniversalEditPeripheryExaminedAsync(periphery, admin, true, resulte, item.Value, "补全审核记录");
            }
        }

        public async Task ExaminesCompletionVideo(Video newVideo, Video currentVideo)
        {
            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.FirstOrDefaultAsync(s => s.Id == examineAdminId);

            //将当前模型和新模型对比 获取差异审核 并补全
            var examines = _videoService.ExaminesCompletion(currentVideo, newVideo);
            if (examines.Count == 0)
            {
                return;
            }
            var video = await _videoRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == newVideo.Id);
            foreach (var item in examines)
            {
                var resulte = "";
                if (item.Value == Operation.EditVideoMainPage)
                {
                    resulte = item.Key as string;
                }
                else
                {
                    using TextWriter text = new StringWriter();
                    var serializer = new JsonSerializer();
                    serializer.Serialize(text, item.Key);
                    resulte = text.ToString();
                }

                await UniversalEditVideoExaminedAsync(video, admin, true, resulte, item.Value, "补全审核记录");
            }
        }


        public async Task<object> GenerateModelFromExamines(object model)
        {
            if (model is Entry)
            {
                var entry = model as Entry;
                var exammines = await _examineRepository.GetAll().AsNoTracking().Where(s => s.EntryId == entry.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
                return exammines.Any() ? await GenerateModelFromExamines(exammines) : throw new Exception("未找到该词条");

            }
            else if (model is Article)
            {
                var article = model as Article;
                var exammines = await _examineRepository.GetAll().AsNoTracking().Where(s => s.ArticleId == article.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
                return exammines.Any() ? await GenerateModelFromExamines(exammines) : throw new Exception("未找到该文章");

            }
            else if (model is Tag)
            {
                var tag = model as Tag;
                var exammines = await _examineRepository.GetAll().AsNoTracking().Where(s => s.TagId == tag.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
                return exammines.Any()
                    ? await GenerateModelFromExamines(exammines)
                    : new Tag
                    {
                        Id = tag.Id
                    };

            }
            else if (model is Periphery)
            {
                var periphery = model as Periphery;
                var exammines = await _examineRepository.GetAll().AsNoTracking().Where(s => s.PeripheryId == periphery.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
                return exammines.Any() ? await GenerateModelFromExamines(exammines) : throw new Exception("未找到该周边");

            }
            else if (model is Video)
            {
                var video = model as Video;
                var exammines = await _examineRepository.GetAll().AsNoTracking().Where(s => s.VideoId == video.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
                return exammines.Any() ? await GenerateModelFromExamines(exammines) : throw new Exception("未找到该视频");

            }
            else
            {
                throw new Exception("不支持的类型");
            }
        }

        public async Task<object> GenerateModelFromExamines(List<Examine> examines)
        {
            if (examines.FirstOrDefault().EntryId != null)
            {
                var entry = new Entry();
                foreach (var item in examines)
                {
                    await _entryService.UpdateEntryDataAsync(entry, item);
                }
                return entry;
            }
            else if (examines.FirstOrDefault().ArticleId != null)
            {
                var article = new Article();
                foreach (var item in examines)
                {
                    await _articleService.UpdateArticleData(article, item);
                }
                return article;
            }
            else if (examines.FirstOrDefault().TagId != null)
            {
                var tag = new Tag();
                foreach (var item in examines)
                {
                    await _tagService.UpdateTagDataAsync(tag, item);
                }
                return tag;
            }
            else if (examines.FirstOrDefault().PeripheryId != null)
            {
                var periphery = new Periphery();
                foreach (var item in examines)
                {
                    await _peripheryService.UpdatePeripheryDataAsync(periphery, item);
                }
                return periphery;
            }
            else if (examines.FirstOrDefault().VideoId != null)
            {
                var video = new Video();
                foreach (var item in examines)
                {
                    await _videoService.UpdateData(video, item);
                }
                return video;
            }
            else
            {
                throw new Exception("不支持的类型");
            }

        }

        #endregion

        #region 补全数据关联
        /// <summary>
        /// 刷新词条Staff关联
        /// </summary>
        /// <returns></returns>
        public async Task RefreshAllEntryStaffRelevances(bool autoCreate, PositionGeneralType type)
        {
            var ids = await _entryRepository.GetAll().AsNoTracking()
                .Where(s => s.Type == EntryType.Game || s.Type == EntryType.Role)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name)==false)
                .Select(s=>s.Id)
                .ToListAsync();
            foreach(var item in ids)
            {
                await RefreshEntryStaffRelevances(item, autoCreate, type);
            }
        }
        /// <summary>
        /// 刷新词条Staff关联
        /// </summary>
        /// <returns></returns>
        public async Task RefreshEntryStaffRelevances(int id, bool autoCreate, PositionGeneralType type)
        {
            var currentEntry = await _entryRepository.GetAll()
                .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                .Include(s => s.Information).ThenInclude(s => s.Additional)
                .FirstOrDefaultAsync(s => s.Id == id);
            var entry = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                .Include(s=>s.Information).ThenInclude(s=>s.Additional)
                .FirstOrDefaultAsync(s => s.Id == id);

            var examineAdminId = _automationUsersOptions.GetOptional(AutomationUsersOptions.SectionName).ExamineAdminId;
            var admin = await _userRepository.FirstOrDefaultAsync(s=>s.Id==examineAdminId);
            if (entry == null)
            {
                return;
            }

            //遍历Staff

            foreach (var item in entry.EntryStaffFromEntryNavigation.Where(s => s.ToEntryNavigation == null && string.IsNullOrWhiteSpace(s.Name) == false && s.PositionGeneral == type))
            {
                var newEntry = await _entryRepository.FirstOrDefaultAsync(s => s.Name == item.Name/*&&(s.Type== EntryType.ProductionGroup||s.Type== EntryType.Staff)*/);
                if (newEntry == null)
                {
                    if (autoCreate)
                    {
                        newEntry = new Entry
                        {
                            Name = item.Name,
                            DisplayName = item.Name,
                            Type = EntryType.Staff,

                        };
                        try
                        {
                            newEntry = await AddNewEntryExaminesAsync(newEntry, admin, "自动创建Staff");
                            _logger.LogInformation("自动创建词条 - {Name}({Id}) 的Staff - {Staff}", entry.Name, entry.Id, newEntry.Name);

                        }
                        catch (Exception ex) when (ex is not ConfigurationException)
                        {
                            _logger.LogError(ex, "自动创建词条失败 - {Name}({Id}) 的Staff - {Staff}", entry.Name, entry.Id, newEntry.Name);

                        }

                    }
                    else
                    {
                        continue;
                    }
                }

                item.Name = null;
                item.ToEntry = newEntry.Id;
                item.ToEntryNavigation = newEntry;
            }

            //保存更改

            var examines = _entryService.ExaminesCompletion(currentEntry, entry);

            if (examines.Any(s => s.Value == Operation.EstablishAddInfor) == false)
            {
                return;
            }
            var examine = examines.FirstOrDefault(s => s.Value == Operation.EstablishAddInfor);
            //序列化
            var resulte = "";
            using (TextWriter text = new StringWriter())
            {
                var serializer = new JsonSerializer();
                serializer.Serialize(text, examine.Key);
                resulte = text.ToString();
            }
            try
            {
                await ExamineEstablishAddInforAsync(currentEntry, examine.Key as EntryAddInfor);
                await UniversalEditExaminedAsync(currentEntry, admin, true, resulte, Operation.EstablishAddInfor, "自动创建Staff");
                await _userService.UpdateUserIntegral(admin);

                _logger.LogInformation("成功刷新词条 - {Name}({Id}) 的Staff关联", entry.Name, entry.Id);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                _logger.LogError(ex, "刷新词条 - {Name}({Id}) 的Staff关联失败", entry.Name, entry.Id);
            }
        }

        #endregion

    }
}
