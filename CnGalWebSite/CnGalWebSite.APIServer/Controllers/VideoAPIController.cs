using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.APIServer.Application.Articles;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Application.Videos;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.Core.Models;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Videos;
using CnGalWebSite.Helper.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Result = CnGalWebSite.DataModel.Model.Result;

namespace CnGalWebSite.APIServer.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/videos/[action]")]
    public class VideoAPIController : SectionEditController<Video, CreateVideoViewModel>
    {
        private static readonly SortMap<Video, VideoSortField> ListSorting =
            new SortMap<Video, VideoSortField>(VideoSortField.Id, VideoSortField.Id)
            .Add(VideoSortField.Id, s => s.Id)
            .Add(VideoSortField.Name, s => s.Name)
            .Add(VideoSortField.IsHidden, s => s.IsHidden)
            .Add(VideoSortField.CanComment, s => s.CanComment)
            .Add(VideoSortField.Priority, s => s.Priority)
            .Add(VideoSortField.Type, s => s.Type)
            .Add(VideoSortField.CreateTime, s => s.CreateTime)
            .Add(VideoSortField.LastEditTime, s => s.LastEditTime);


        
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<ApplicationUser, string> _userRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<ThumbsUp, long> _thumbsUpRepository;
        private readonly IRepository<Comment, long> _commentUpRepository;
        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IArticleService _articleService;
        private readonly IEntryService _entryService;
        private readonly IVideoService _videoService;
        private readonly IAppHelper _appHelper;
        private readonly IExamineService _examineService;
        private readonly IUserService _userService;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly IEditRecordService _editRecordService;
        private readonly ILogger<VideoAPIController> _logger;
        private readonly IQueryService _queryService;
        private readonly IAiContentService _aiContentService;

        private readonly RecordHistoryService _recordHistory;

        public VideoAPIController(IArticleService articleService, IRepository<Comment, long> commentUpRepository, IRepository<ThumbsUp, long> thumbsUpRepository, IUserService userService, ILogger<VideoAPIController> logger,
        IExamineService examineService, IEntryService entryService, IRepository<ApplicationUser, string> userRepository, IWebHostEnvironment webHostEnvironment, IEditRecordService editRecordService,
         IRepository<Article, long> articleRepository, IAppHelper appHelper, IRepository<Examine, long> examineRepository, IVideoService videoService,
        IRepository<Entry, int> entryRepository, IRepository<Video, long> videoRepository, IQueryService queryService, RecordHistoryService recordHistory, IAiContentService aiContentService, EditRecordUnitOfWork work)
            : base(work, appHelper, editRecordService, EditLayout.Video)
        {
            
            _entryRepository = entryRepository;
            _appHelper = appHelper;
            _articleRepository = articleRepository;
            _thumbsUpRepository = thumbsUpRepository;
            _commentUpRepository = commentUpRepository;
            _articleService = articleService;
            _examineRepository = examineRepository;
            _examineService = examineService;
            _entryService = entryService;
            _userService = userService;
            _userRepository = userRepository;
            _webHostEnvironment = webHostEnvironment;
            _editRecordService = editRecordService;
            _videoRepository = videoRepository;
            _videoService = videoService;
            _logger = logger;
            _queryService = queryService;
            _recordHistory = recordHistory;
            _aiContentService = aiContentService;
        }

        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<VideoViewModel>> GetViewAsync(long id, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //通过Id获取文章
            var video = await _videoRepository.GetAll().AsNoTracking()
                .Include(s => s.CreateUser)
                .Include(s => s.VideoRelationFromVideoNavigation).ThenInclude(s => s.ToVideoNavigation)
                .Include(s => s.Entries)
                  .Include(s => s.Articles)
                  .Include(s => s.Pictures)
                .Include(s => s.Outlinks)
                .Include(s => s.Examines).ThenInclude(s => s.ApplicationUser)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (video == null)
            {
                return NotFound();
            }


            //判断当前是否隐藏
            if (video.IsHidden == true)
            {
                if (user == null || _userService.CheckCurrentUserRole( "Admin") != true)
                {
                    return NotFound();
                }
            }

            var states = user == null ? null :
                await SectionQuery.ReadAsync(_examineRepository.GetAll(), EditLayout.Video, video.Id, user.Id);
            if (states != null)
            {
                foreach (var section in EditLayout.Video.Sections)
                    if (states[section.Operation] == EditState.Preview)
                        await _videoService.UpdateData(video, states.Pending(section.Operation));
            }

            //建立视图模型
            var model = _videoService.GetViewModel(video);
            model.RelatedEntries = await _aiContentService.ApplyToEntryCardsAsync(model.RelatedEntries, aiMode, HttpContext.RequestAborted);
            model.CommentCount = await _commentUpRepository.CountAsync(s => s.VideoId == id);

            if (states != null)
            {
                model.MainState = states[Operation.EditVideoMain];
                model.MainPageState = states[Operation.EditVideoMainPage];
                model.ImagesState = states[Operation.EditVideoImages];
                model.RelevancesState = states[Operation.EditVideoRelevanes];
            }

            //复制数据
            var createUser = video.CreateUser;
            if (createUser == null)
            {
                video.CreateUser = createUser = video.Examines.First(s => s.IsPassed == true).ApplicationUser;
            }


            model.UserInfor = await _userService.GetUserInforViewModel(createUser);
            //添加版权Tag
            if(model.IsCreatedByCurrentUser)
            {
                model.UserInfor.Ranks.Add(new DataModel.ViewModel.Ranks.RankViewModel
                {
                    Type = RankType.Rank,
                    Text = "作者",
                });
            }
            else
            {
                model.UserInfor.Ranks.Add(new DataModel.ViewModel.Ranks.RankViewModel
                {
                    Type = RankType.Rank,
                    Text = "搬运",
                });
            }

            //判断是否有权限编辑
            if (user != null && _userService.CheckCurrentUserRole( "Editor") == true)
            {
                model.Authority = true;
            }
            else
            {
                if (user != null && user.Id == video.CreateUser.Id)
                {
                    model.Authority = true;
                }
                else
                {
                    model.Authority = false;
                }
            }


            //增加阅读次数
            _videoRepository.Clear();
            _ = await _videoRepository.GetAll().Where(s => s.Id == video.Id).ExecuteUpdateAsync(s=>s.SetProperty(s => s.ReaderCount, b => b.ReaderCount + 1));

            return model;
        }

        protected override Task<Target> FindTargetAsync(long id) =>
            _videoRepository.GetAll().Where(s => s.Id == id && !s.IsHidden)
                .Select(s => new Target(s.Name, s.CreateUserId)).SingleOrDefaultAsync();

        protected override Task ReplayAsync(Video value, Examine record) => _videoService.UpdateData(value, record);

        protected override List<KeyValuePair<object, Operation>> Differences(Video before, Video after, bool creating) =>
            _videoService.ExaminesCompletion(before, after, creating);

        protected override IQueryable<Video> EditQuery(long id, Operation? part)
        {
            var query = _videoRepository.GetAll().Where(s => s.Id == id && !s.IsHidden);
            if (part is null or Operation.EditVideoImages)
                query = query.Include(s => s.Pictures);
            if (part is null or Operation.EditVideoRelevanes)
                query = query
                    .Include(s => s.Outlinks)
                    .Include(s => s.Articles)
                    .Include(s => s.Entries)
                    .Include(s => s.VideoRelationFromVideoNavigation).ThenInclude(s => s.ToVideoNavigation);
            return query;
        }

        protected override Task<BaseEditModel> ProjectAsync(Video video, Operation part) =>
            Task.FromResult<BaseEditModel>(part switch
            {
                Operation.EditVideoMain => _videoService.GetEditMain(video),
                Operation.EditVideoMainPage => _videoService.GetEditMainPage(video),
                Operation.EditVideoImages => _videoService.GetEditImages(video),
                Operation.EditVideoRelevanes => _videoService.GetEditRelevances(video),
                _ => throw new ArgumentOutOfRangeException(nameof(part))
            });

        protected override async Task<Result> PrepareAsync(Video value, BaseEditModel input) =>
            input switch
            {
                EditVideoMainViewModel model => await PrepareMain(value, model),
                EditVideoMainPageViewModel model => PrepareMainPage(value, model),
                EditVideoImagesViewModel model => PrepareImages(value, model),
                EditVideoRelevancesViewModel model => await PrepareRelevances(value, model),
                _ => throw new ArgumentOutOfRangeException(nameof(input))
            };

        private async Task<Result> PrepareMain(Video newVideo, EditVideoMainViewModel model)
        {
            model.Name = model.Name?.Trim();
            if (await _videoRepository.GetAll().AnyAsync(s => s.Name == model.Name && s.Id != model.Id))
            {
                return new Result { Error = "该视频的名称与其他视频重复", Successful = false };
            }
            _videoService.SetDataFromEditMain(newVideo, model);
            return null;
        }

        private Result PrepareMainPage(Video newVideo, EditVideoMainPageViewModel model)
        {
            _videoService.SetDataFromEditMainPage(newVideo, model);
            return null;
        }

        private Result PrepareImages(Video newVideo, EditVideoImagesViewModel model)
        {
            foreach (var item in model.Images)
            {
                if (item.Image.Contains("image.cngal.org") == false && item.Image.Contains("pic.cngal.top") == false)
                {
                    return new Result { Successful = false, Error = "相册中不能添加外部图片：" + item.Image };
                }
            }
            foreach (var item in model.Images)
            {
                if (model.Images.Count(s => s.Image == item.Image) > 1)
                {
                    return new Result { Error = "图片链接不能重复，重复的链接：" + item.Image, Successful = false };
                }
            }
            _videoService.SetDataFromEditImages(newVideo, model);
            return null;
        }

        private async Task<Result> PrepareRelevances(Video newVideo, EditVideoRelevancesViewModel model)
        {
            model.Roles.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.staffs.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Groups.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Games.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.articles.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.news.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.videos.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.others.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            var entryIds = new List<int>();
            var entryNames = new List<string>();
            var articleIds = new List<long>();
            var articleNames = new List<string>();
            var videoIds = new List<long>();
            var videoNames = new List<string>();
            entryNames.AddRange(model.Games.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Groups.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.staffs.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Roles.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            articleNames.AddRange(model.articles.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            articleNames.AddRange(model.news.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            videoNames.AddRange(model.videos.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            try
            {
                entryIds = await _entryService.GetEntryIdsFromNames(entryNames);
                articleIds = await _articleService.GetArticleIdsFromNames(articleNames);
                videoIds = await _videoService.GetIdsFromNames(videoNames);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Successful = false, Error = ex.Message };
            }
            var entries = await _entryRepository.GetAll().Where(s => entryIds.Contains(s.Id)).ToListAsync();
            var articles = await _articleRepository.GetAll().Where(s => articleIds.Contains(s.Id)).ToListAsync();
            var videos = await _videoRepository.GetAll().Where(s => videoIds.Contains(s.Id)).ToListAsync();
            _videoService.SetDataFromEditRelevances(newVideo, model, entries, articles, videos);
            return null;
        }

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditVideoMainViewModel>> EditMainAsync(long id) =>
            ReadPartAsync<EditVideoMainViewModel>(id, Operation.EditVideoMain);

        [HttpPost]
        public Task<ActionResult<Result>> EditMainAsync(EditVideoMainViewModel model) =>
            SavePartAsync(model, Operation.EditVideoMain);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditVideoImagesViewModel>> EditImagesAsync(long Id) =>
            ReadPartAsync<EditVideoImagesViewModel>(Id, Operation.EditVideoImages);

        [HttpPost]
        public Task<ActionResult<Result>> EditImagesAsync(EditVideoImagesViewModel model) =>
            SavePartAsync(model, Operation.EditVideoImages);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditVideoRelevancesViewModel>> EditRelevances(long Id) =>
            ReadPartAsync<EditVideoRelevancesViewModel>(Id, Operation.EditVideoRelevanes);

        [HttpPost]
        public Task<ActionResult<Result>> EditRelevances(EditVideoRelevancesViewModel model) =>
            SavePartAsync(model, Operation.EditVideoRelevanes);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditVideoMainPageViewModel>> EditMainPageAsync(long Id) =>
            ReadPartAsync<EditVideoMainPageViewModel>(Id, Operation.EditVideoMainPage);

        [HttpPost]
        public Task<ActionResult<Result>> EditMainPageAsync(EditVideoMainPageViewModel model) =>
            SavePartAsync(model, Operation.EditVideoMainPage);

        [HttpPost]
        public async Task<ActionResult<Result>> CreateAsync(CreateVideoViewModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //检查是否超过编辑上限
            if (await _examineRepository.CountAsync(s => s.ApplicationUserId == user.Id && s.IsPassed == null) > ToolHelper.MaxEditorCount)
            {
                return new Result { Successful = false, Error = "当前已超过最大待审核编辑数目，请等待审核通过后继续编辑，长时间未更新请联系管理员" };
            }
            //判断名称是否重复
            if (await _videoRepository.FirstOrDefaultAsync(s => s.Name == model.Main.Name) != null)
            {
                return new Result { Error = "该视频的名称与其他视频重复", Successful = false };
            }

            //预处理
            //检查图片链接 是否包含外链
            foreach (var item in model.Images.Images)
            {
                if (item.Image.Contains("image.cngal.org") == false && item.Image.Contains("pic.cngal.top") == false)
                {
                    return new Result { Successful = false, Error = "相册中不能添加外部图片：" + item.Image };
                }
            }
            //检查是否重复
            foreach (var item in model.Images.Images)
            {
                if (model.Images.Images.Count(s => s.Image == item.Image) > 1)
                {
                    return new Result { Error = "图片链接不能重复，重复的链接：" + item.Image, Successful = false };

                }
            }


            //处理原始数据 删除空项目
            model.Relevances.Roles.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.staffs.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.Groups.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.Games.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.articles.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.news.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.videos.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            model.Relevances.others.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));


            //预处理 建立词条关联信息
            //判断关联是否存在
            var entryIds = new List<int>();
            var entryNames = new List<string>();

            var articleIds = new List<long>();
            var articleNames = new List<string>();

            var videoIds = new List<long>();
            var videoNames = new List<string>();

            entryNames.AddRange(model.Relevances.Games.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Relevances.Groups.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Relevances.staffs.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Relevances.Roles.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));

            //建立文章关联信息
            articleNames.AddRange(model.Relevances.articles.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            articleNames.AddRange(model.Relevances.news.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));

            //建立视频关联信息
            videoNames.AddRange(model.Relevances.videos.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));

            try
            {
                entryIds = await _entryService.GetEntryIdsFromNames(entryNames);
                articleIds = await _articleService.GetArticleIdsFromNames(articleNames);
                videoIds = await _videoService.GetIdsFromNames(videoNames);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Successful = false, Error = ex.Message };
            }

            //获取词条文章
            var entries = await _entryRepository.GetAll().Where(s => entryIds.Contains(s.Id)).ToListAsync();
            var articles = await _articleRepository.GetAll().Where(s => articleIds.Contains(s.Id)).ToListAsync();
            var vidoes = await _videoRepository.GetAll().Where(s => videoIds.Contains(s.Id)).ToListAsync();


            var newVideo = new Video
            {
                CreateTime = DateTime.Now.ToCstTime()
            };
            _videoService.SetDataFromEditMain(newVideo, model.Main);
            _videoService.SetDataFromEditMainPage(newVideo, model.MainPage);
            _videoService.SetDataFromEditRelevances(newVideo, model.Relevances, entries, articles, vidoes);
            _videoService.SetDataFromEditImages(newVideo, model.Images);

            var video = new Video();
            //获取审核记录
            try
            {
                video = await _examineService.AddNewVideoExaminesAsync(newVideo, user, model.Note);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Successful = false, Error = ex.Message };

            }

            //创建视频成功
            return new Result { Successful = true, Error = video.Id.ToString() };

        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> HideAsync(HiddenArticleModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            await _videoRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s=>s.SetProperty(s => s.IsHidden, b => model.IsHidden));

            foreach (var item in model.Ids)
            {
                _logger.LogInformation("管理员 - {name}({id}){operation}视频 - Id:{entryId}", user.UserName, user.Id, (model.IsHidden ? "隐藏" : "取消隐藏"), item);
            }


            return new Result { Successful = true };
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> EditPriorityAsync(EditArticlePriorityViewModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            await _videoRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s=>s.SetProperty(s => s.Priority, b => b.Priority + model.PlusPriority));
            foreach (var item in model.Ids)
            {
                _logger.LogInformation("管理员 - {name}({id}) 修改视频 - Id:{entryId} 优先级为：{PlusPriority}", user.UserName, user.Id,item, model.PlusPriority);
            }

            return new Result { Successful = true };
        }

        /// <summary>
        /// 获取编辑记录概览
        /// </summary>
        /// <param name="contrastId">要对比的编辑记录</param>
        /// <param name="currentId">当前最新的编辑记录</param>
        /// <returns></returns>
        [HttpGet("{contrastId}/{currentId}")]
        [AllowAnonymous]
        public async Task<ActionResult<VideoContrastEditRecordViewModel>> GetContrastEditRecordViewsAsync(long contrastId, long currentId)
        {
            var contrastExamine = contrastId > 0
                ? await _examineRepository.FirstOrDefaultAsync(s => s.Id == contrastId)
                : null;
            var currentExamine = await _examineRepository.FirstOrDefaultAsync(s => s.Id == currentId);

            if (currentExamine == null || currentExamine.VideoId == null
                || (contrastId > 0 && (contrastExamine == null || contrastExamine.VideoId != currentExamine.VideoId)))
            {
                return NotFound("编辑记录Id不正确");
            }
            if (currentExamine.IsPassed != true || (contrastId > 0 && contrastExamine.IsPassed != true))
            {
                return BadRequest("请选择已通过的编辑记录");
            }

            var result = await _recordHistory.CompareAsync<VideoViewModel>(currentExamine, contrastId);
            if (!result.Success)
            {
                return BadRequest(result.Error);
            }

            var model = new VideoContrastEditRecordViewModel
            {
                ContrastId = contrastId,
                CurrentId = currentId,
                ContrastModel = result.Before,
                CurrentModel = result.After,
            };

            return model;
        }

        /// <summary>
        /// 获取编辑信息汇总
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<EditVideoInforBindModel>> GetEditInforBindModelAsync(long id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var periphery = await _videoRepository.FirstOrDefaultAsync(s => s.Id == id);
            if (periphery == null)
            {
                return NotFound("无法找到该视频");
            }
            var model = new EditVideoInforBindModel
            {
                Id = id,
                Name = periphery.Name
            };

            //获取编辑记录
            model.Examines = await _examineService.GetExaminesToNormalListAsync(_examineRepository.GetAll().Where(s => s.VideoId == id && (s.IsPassed == true || (user != null && s.IsPassed == null && s.ApplicationUserId == user.Id))), true);
            model.Examines = model.Examines.OrderByDescending(s => s.ApplyTime).ToList();
            //获取编辑状态
            model.State = await _videoService.GetEditState(user, id);

            return model;
        }

        /// <summary>
        /// 获取输入提示 所有视频名称
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<string>>> GetNamesAsync()
        {
            return await _videoRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Name).ToArrayAsync();
        }

        /// <summary>
        /// 获取输入提示 所有视频类型
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<string>>> GetTypesAsync()
        {
            return (await _videoRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false && string.IsNullOrWhiteSpace(s.Type) == false).Select(s => s.Type).ToListAsync()).Purge();
        }

        /// <summary>
        /// 撤销编辑
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> RevokeExamine(RevokeExamineModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //查找审核
            var examine = await _examineRepository.FirstOrDefaultAsync(s => s.VideoId == model.Id && s.ApplicationUserId == user.Id && s.Operation == model.ExamineType && s.IsPassed == null);
            if (examine != null)
            {
                await _examineRepository.DeleteAsync(examine);
                //删除以此审核为前置审核的
                await _examineRepository.DeleteAsync(s => s.PrepositionExamineId == examine.Id);
                return new Result { Successful = true };
            }
            else
            {
                return new Result { Successful = false, Error = "找不到目标审核记录" };
            }

        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<VideoOverviewModel, VideoSortField>> List(QueryParameterModel<VideoSortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<Video, VideoSortField>(_videoRepository.GetAll().AsSingleQuery().Where(s => string.IsNullOrWhiteSpace(s.Name) == false), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Name.Contains(model.SearchText)), ListSorting);

            return new QueryResultModel<VideoOverviewModel, VideoSortField>
            {
                Items = await items.Select(s => new VideoOverviewModel
                {
                    Id = s.Id,
                    Name = s.Name,
                    IsHidden = s.IsHidden,
                    CanComment = s.CanComment,
                    Priority = s.Priority,
                    Type = s.Type,
                    CreateTime = s.CreateTime,
                    LastEditTime = s.LastEditTime
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }
    }
}
