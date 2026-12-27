using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.APIServer.Application.Articles;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Perfections;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.Tags;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Application.Videos;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.Core.Models;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.ExamineModel;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Ranks;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.Extensions;
using CnGalWebSite.Helper.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Result = CnGalWebSite.DataModel.Model.Result;

namespace CnGalWebSite.APIServer.Controllers
{

    [Authorize]
    [ApiController]
    [Route("api/entries/[action]")]
    public partial class EntriesAPIController : SectionEditController<Entry, EstablishEntryViewModel>
    {
        private static readonly SortMap<EntryInformationType, EntryInformationTypeSortField> ListEntryInformationTypesSorting =
            new SortMap<EntryInformationType, EntryInformationTypeSortField>(EntryInformationTypeSortField.Id, EntryInformationTypeSortField.Id)
            .Add(EntryInformationTypeSortField.Icon, s => s.Icon)
            .Add(EntryInformationTypeSortField.IsHidden, s => s.IsHidden)
            .Add(EntryInformationTypeSortField.Name, s => s.Name)
            .Add(EntryInformationTypeSortField.Description, s => s.Description)
            .Add(EntryInformationTypeSortField.Id, s => s.Id);

        private static readonly SortMap<Entry, EntrySortField> ListSorting =
            new SortMap<Entry, EntrySortField>(EntrySortField.Id, EntrySortField.Id)
            .Add(EntrySortField.Id, s => s.Id)
            .Add(EntrySortField.Name, s => s.Name)
            .Add(EntrySortField.IsHidden, s => s.IsHidden)
            .Add(EntrySortField.CanComment, s => s.CanComment ?? true)
            .Add(EntrySortField.Priority, s => s.Priority)
            .Add(EntrySortField.Type, s => s.Type)
            .Add(EntrySortField.IsHideOutlink, s => s.IsHideOutlink);


        
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Tag, int> _tagRepository;
        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Periphery, long> _peripheryRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IRepository<Lottery, long> _lotteryRepository;
        private readonly IRepository<EntryInformationType, long> _entryInformationTypeRepository;
        private readonly IAppHelper _appHelper;
        private readonly IEntryService _entryService;
        private readonly IArticleService _articleService;
        private readonly IVideoService _videoService;
        private readonly IExamineService _examineService;
        private readonly IPerfectionService _perfectionService;
        private readonly IEditRecordService _editRecordService;
        private readonly ILogger<EntriesAPIController> _logger;
        private readonly IUserService _userService;
        private readonly IQueryService _queryService;
        private readonly IAiContentService _aiContentService;

        private readonly RecordHistoryService _recordHistory;

        public EntriesAPIController( IRepository<Article, long> articleRepository, IRepository<Periphery, long> peripheryRepository, IVideoService videoService, IRepository<Lottery, long> lotteryRepository,
        IPerfectionService perfectionService, IRepository<Examine, long> examineRepository, IArticleService articleService, IEditRecordService editRecordService, ILogger<EntriesAPIController> logger, IUserService userService,
        IAppHelper appHelper, IRepository<Entry, int> entryRepository, IRepository<Tag, int> tagRepository, IEntryService entryService, IExamineService examineService, IRepository<Video, long> videoRepository, IQueryService queryService,
        IRepository<EntryInformationType, long> entryInformationTypeRepository, RecordHistoryService recordHistory, IAiContentService aiContentService, EditRecordUnitOfWork work)
            : base(work, appHelper, editRecordService, EditLayout.Entry)
        {
            
            _work = work;
            _entryRepository = entryRepository;
            _tagRepository = tagRepository;
            _appHelper = appHelper;
            _articleRepository = articleRepository;
            _examineRepository = examineRepository;
            _entryService = entryService;
            _examineService = examineService;
            _perfectionService = perfectionService;
            _articleService = articleService;
            _peripheryRepository = peripheryRepository;
            _editRecordService = editRecordService;
            _logger = logger;
            _videoService = videoService;
            _videoRepository = videoRepository;
            _lotteryRepository = lotteryRepository;
            _userService = userService;
            _queryService = queryService;
            _entryInformationTypeRepository = entryInformationTypeRepository;
            _recordHistory = recordHistory;
            _aiContentService = aiContentService;
        }

        /// <summary>
        /// 通过Id获取为页面显示优化后的词条信息
        /// </summary>
        /// <param name="id"></param>
        /// <param name="renderMarkdown">渲染Markdown</param>
        /// <param name="aiMode">AI内容模式</param>
        /// <returns></returns>
        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<EntryIndexViewModel>> GetEntryViewAsync(int id, [FromQuery] bool renderMarkdown = true, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //通过Id获取词条 
            var entry = await _entryRepository.GetAll()
                    .Include(s => s.Outlinks)
                    .Include(s=>s.Audio)
                    .Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images)
                    .Include(s => s.Booking).ThenInclude(s=>s.Goals)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.Audio)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.Information)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.Outlinks)
                    .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.EntryStaffToEntryNavigation).ThenInclude(s => s.FromEntryNavigation)
                    .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.Information)
                    .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation).ThenInclude(s => s.Outlinks)
                    .Include(s => s.Articles).ThenInclude(s => s.CreateUser)
                    .Include(s => s.Videos).ThenInclude(s => s.CreateUser)
                    .Include(s => s.Articles).ThenInclude(s => s.Entries)
                    .Include(s => s.Information)
                    .Include(s => s.Tags)
                    .Include(s => s.Pictures)
                    .Include(s=>s.Releases)
                    .FirstOrDefaultAsync(x => x.Id == id);


            if (entry == null)
            {
                return NotFound();
            }
            //判断当前是否隐藏
            if (entry.IsHidden == true)
            {
                if (user == null || _userService.CheckCurrentUserRole( "Editor") != true)
                {
                    return NotFound();
                }
            }

            //读取审核信息
            var states = user == null ? null :
                await SectionQuery.ReadAsync(_examineRepository.GetAll(), EditLayout.Entry, entry.Id, user.Id);
            HashSet<int> originalLinks = null;
            if (states != null)
            {
                originalLinks = entry.EntryRelationFromEntryNavigation.Select(r => r.ToEntryNavigation.Id).ToHashSet();
                foreach (var section in EditLayout.Entry.Sections)
                    if (states[section.Operation] == EditState.Preview)
                        await _entryService.UpdateEntryDataAsync(entry, states.Pending(section.Operation));
            }

            _entryRepository.Clear();
            if (string.IsNullOrWhiteSpace(entry.Name))
            {
                return NotFound();
            }

            // 只在投稿人自己的详情预览中回放关联角色与所属游戏，历史版本和公开内容保持原样。
            if (states != null)
            {
                if (entry.Type == EntryType.Game) await PreviewGameRolesAsync(entry, originalLinks, user.Id);
                else if (entry.Type == EntryType.Role) await PreviewRoleGamesAsync(entry, user.Id);
            }
            var model = await _entryService.GetEntryIndexViewModelAsync(entry, renderMarkdown);

            if (aiMode != AiContentMode.None)
            {
                var relatedGames = model.EntryRelevances.Where(x => x.Type == EntryType.Game)
                    .Concat(model.StaffGames).Select(x => x.Id).Distinct().ToArray();
                var classifications = await _aiContentService.ClassifyGamesAsync(relatedGames);
                bool IncludeGame(EntryInforTipViewModel item) => item.Type != EntryType.Game || aiMode switch
                {
                    AiContentMode.Hide => !classifications.GetValueOrDefault(item.Id),
                    AiContentMode.Only => classifications.GetValueOrDefault(item.Id),
                    _ => true,
                };
                model.EntryRelevances = model.EntryRelevances.Where(IncludeGame).ToList();
                model.StaffGames = model.StaffGames.Where(x => aiMode switch
                {
                    AiContentMode.Hide => !classifications.GetValueOrDefault(x.Id),
                    AiContentMode.Only => classifications.GetValueOrDefault(x.Id),
                    _ => true,
                }).ToList();
                if (aiMode == AiContentMode.Mask)
                {
                    foreach (var item in model.EntryRelevances.Where(x => x.Type == EntryType.Game).Concat(model.StaffGames))
                        item.IsAiGenerated = classifications.GetValueOrDefault(item.Id);
                }
            }

            if (states != null)
            {
                model.MainState = states[Operation.EstablishMain];
                model.InforState = states[Operation.EstablishAddInfor];
                model.MainPageState = states[Operation.EstablishMainPage];
                model.ImagesState = states[Operation.EstablishImages];
                model.RelevancesState = states[Operation.EstablishRelevances];
                model.TagState = states[Operation.EstablishTags];
                model.AudioState = states[Operation.EstablishAudio];
                model.WebsiteState = states[Operation.EstablishWebsite];
            }

            //获取各部分状态

            //增加词条阅读次数
            
            await _appHelper.EntryReaderNumUpAsync(entry.Id);

            return model;
        }

        [AllowAnonymous]
        [HttpPost]
        public async Task<PagedResultDto<EntryInforTipViewModel>> GetEntryHomeListAsync(PagedSortedAndFilterInput<EntrySortField> input)
        {
            return await _entryService.GetPaginatedResult(input);
        }

        protected override Task<Target> FindTargetAsync(long id) =>
            _entryRepository.GetAll().Where(s => s.Id == id && !s.IsHidden)
                .Select(s => new Target(s.Name, null)).SingleOrDefaultAsync();

        protected override Task ReplayAsync(Entry value, Examine record) => _entryService.UpdateEntryDataAsync(value, record);

        protected override List<KeyValuePair<object, Operation>> Differences(Entry before, Entry after, bool creating) =>
            _entryService.ExaminesCompletion(before, after, creating);

        protected override IQueryable<Entry> EditQuery(long id, Operation? part)
        {
            var query = _entryRepository.GetAll().Where(s => s.Id == id && !s.IsHidden);
            if (part is null or Operation.EstablishAddInfor)
                query = query
                    .Include(s=>s.Booking).ThenInclude(s=>s.Goals)
                    // 附加信息编辑与历史审核回放需要加载既有 Additional 子集合
#pragma warning disable CS0618
                    .Include(s => s.Information).ThenInclude(s => s.Additional)
#pragma warning restore CS0618
                    .Include(s=>s.EntryStaffFromEntryNavigation).ThenInclude(s=>s.ToEntryNavigation)
                    .Include(s=>s.Releases)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation);
            if (part is null or Operation.EstablishImages)
                query = query.Include(s => s.Pictures);
            if (part is null or Operation.EstablishRelevances)
                query = query
                    .Include(s => s.Outlinks)
                    .Include(s => s.Articles)
                    .Include(s => s.Videos)
                    .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation);
            if (part is null or Operation.EstablishTags)
                query = query.Include(s => s.Tags);
            if (part is null or Operation.EstablishAudio)
                query = query.Include(s => s.Audio);
            if (part is null or Operation.EstablishWebsite)
                query = query.Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images);
            return query;
        }

        protected override object RevisionFields(EditSection part, Entry original, BaseEditModel published)
        {
            if (published is not EditAddInforViewModel info) return base.RevisionFields(part, original, published);

            // 表单模板、CV 和制作人员的展示方式取决于主要信息中的类型。
            // 按实际附加信息校验，避免同批类型修改产生冲突，同时覆盖切换类型后隐藏的旧值。
            return new
            {
                original.Id,
                Information = original.Information.OrderBy(i => i.Id),
                Staffs = original.EntryStaffFromEntryNavigation.OrderBy(s => s.EntryStaffId).Select(s => new
                {
                    s.EntryStaffId, s.ToEntry, s.Name, s.CustomName, s.Modifier, s.SubordinateOrganization,
                    s.PositionGeneral, s.PositionOfficial, LinkedName = s.ToEntryNavigation?.Name,
                    DisplayName = s.ToEntryNavigation?.DisplayName
                }),
                Releases = original.Releases.OrderBy(r => r.Id).Select(r => new
                {
                    r.Id, r.Name, r.Engine, r.Link, r.GamePlatformTypes, r.PublishPlatformName,
                    r.PublishPlatformType, r.Time, r.TimeNote, r.Type
                }),
                info.Booking,
                LotteryId = original.Booking?.LotteryId ?? 0
            };
        }

        protected override async Task<BaseEditModel> ProjectAsync(Entry entry, Operation part) =>
            part switch
            {
                Operation.EstablishMain => _entryService.GetEditMainViewModel(entry),
                Operation.EstablishAddInfor => await _entryService.GetEditAddInforViewModel(entry),
                Operation.EstablishMainPage => _entryService.GetEditMainPageViewModel(entry),
                Operation.EstablishImages => _entryService.GetEditImagesViewModel(entry),
                Operation.EstablishRelevances => ProjectRelevances(entry),
                Operation.EstablishTags => _entryService.GetEditTagsViewModel(entry),
                Operation.EstablishAudio => _entryService.GetEditAudioViewModel(entry),
                Operation.EstablishWebsite => _entryService.GetEditWebsitViewModel(entry),
                _ => throw new ArgumentOutOfRangeException(nameof(part))
            };

        protected override async Task<Result> PrepareAsync(Entry value, BaseEditModel input) =>
            input switch
            {
                EditMainViewModel model => await PrepareMain(value, model),
                EditAddInforViewModel model => await PrepareAddInfor(value, model),
                EditMainPageViewModel model => PrepareMainPage(value, model),
                EditImagesViewModel model => PrepareImages(value, model),
                EditRelevancesViewModel model => await PrepareRelevances(value, model),
                EditEntryTagViewModel model => await PrepareTags(value, model),
                EditAudioViewModel model => PrepareAudio(value, model),
                EditEntryWebsiteViewModel model => PrepareWebsite(value, model),
                _ => throw new ArgumentOutOfRangeException(nameof(input))
            };

        private async Task<Result> PrepareMain(Entry newEntry, EditMainViewModel model)
        {
            model.Name = model.Name?.Trim();
            var validation = EntryEditNames.Prepare(model);
            if (!validation.Successful)
            {
                return validation;
            }
            if (await _entryRepository.GetAll().AnyAsync(s => s.Name == model.Name && s.Id != model.Id))
            {
                return new Result { Error = "该词条的名称与其他词条重复", Successful = false };
            }
            _entryService.SetDataFromEditMainViewModel(newEntry, model);
            return null;
        }

        private async Task<Result> PrepareAddInfor(Entry newEntry, EditAddInforViewModel model)
        {
            var validation = await EntryEditNames.PrepareAsync(model, _entryRepository.GetAll().Select(e => e.Name));
            if (!validation.Successful)
            {
                return validation;
            }
            var lotteryId = await FindBookingLotteryIdAsync(model.Booking.LotteryName);
            if (lotteryId == null)
            {
                return new Result { Successful = false, Error = "预约关联抽奖不存在" };
            }
            await _entryService.SetDataFromEditAddInforViewModelAsync(newEntry, model, lotteryId.Value);
            return null;
        }

        private Result PrepareMainPage(Entry newEntry, EditMainPageViewModel model)
        {
            _entryService.SetDataFromEditMainPageViewModel(newEntry, model);
            return null;
        }

        private Result PrepareImages(Entry newEntry, EditImagesViewModel model)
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
            _entryService.SetDataFromEditImagesViewModel(newEntry, model);
            return null;
        }

        private async Task<Result> PrepareRelevances(Entry newEntry, EditRelevancesViewModel model)
        {
            await PrepareRelevancesAsync(model);
            var entryIds = new List<int>();
            var entryNames = new List<string>();
            var videoIds = new List<long>();
            var videoNames = new List<string>();
            var articleIds = new List<long>();
            var articleNames = new List<string>();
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
            var parentGame = _parentGame ?? await ResolvePendingParentGameAsync(newEntry);
            if (parentGame != null && entries.All(e => e.Id != parentGame.Id)) entries.Add(parentGame);
            _entryService.SetDataFromEditRelevancesViewModel(newEntry, model, entries, articles,videos);
            return null;
        }

        private async Task<Result> PrepareTags(Entry newEntry, EditEntryTagViewModel model)
        {
            var validation = await EntryEditNames.PrepareAsync(model, _tagRepository.GetAll().Select(t => t.Name));
            if (!validation.Successful)
            {
                return validation;
            }
            var names = model.Tags.Select(t => t.DisplayName).Distinct().ToArray();
            var query = _tagRepository.GetAll().AsNoTracking();
            var byName = await query.Where(t => names.Contains(t.Name)).ToDictionaryAsync(t => t.Name);
            var tags = new List<Tag>();
            var seen = new HashSet<int>();
            foreach (var name in names)
            {
                // 数据库的名称比较可能忽略大小写等差异。
                var tag = byName.GetValueOrDefault(name) ?? await query.FirstOrDefaultAsync(t => t.Name == name);
                if (tag == null) return new Result { Error = $"标签 {name} 不存在" };
                if (seen.Add(tag.Id)) tags.Add(tag);
            }
            var added = tags.ExceptBy(newEntry.Tags.Select(t => t.Id), t => t.Id).ToList();
            if (added.Count > 0)
            {
                var options = new EntryTagOptions(await TagTreeQuery.ReadAsync(query), newEntry.Type);
                var invalid = options.Unavailable(added.Select(t => t.Name));
                if (invalid.Length > 0)
                    return new Result { Error = $"{newEntry.Type.GetDisplayName()}词条不能添加标签「{string.Join("」、「", invalid)}」，请选择对应类型的标签。" };
            }
            _entryService.SetDataFromEditTagsViewModel(newEntry, model, tags);
            return null;
        }

        private Result PrepareAudio(Entry newEntry, EditAudioViewModel model)
        {
            foreach (var item in model.Audio)
            {
                if (model.Audio.Count(s => s.Url == item.Url) > 1)
                {
                    return new Result { Error = $"{item.Name} 与其他音频重复了，链接：{item.Url}", Successful = false };
                }
            }
            _entryService.SetDataFromEditAudioViewModel(newEntry, model);
            return null;
        }

        private Result PrepareWebsite(Entry newEntry, EditEntryWebsiteViewModel model)
        {
            foreach (var item in model.Images)
            {
                if (model.Images.Count(s => s.Image == item.Image&&s.Type==item.Type) > 1)
                {
                    return new Result { Error = "相同类型的图片链接不能重复，重复的链接：" + item.Image, Successful = false };
                }
            }
            _entryService.SetDataFromEditWebsiteViewModel(newEntry, model);
            return null;
        }

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditMainViewModel>> EditMainAsync(int id) =>
            ReadPartAsync<EditMainViewModel>(id, Operation.EstablishMain);

        [HttpPost]
        public Task<ActionResult<Result>> EditMainAsync(EditMainViewModel model) =>
            SavePartAsync(model, Operation.EstablishMain);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditAddInforViewModel>> EditAddInforAsync(int Id) =>
            ReadPartAsync<EditAddInforViewModel>(Id, Operation.EstablishAddInfor);

        private async Task<int?> FindBookingLotteryIdAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return 0;
            }

            var trimmed = name.Trim();
            var candidates = await _lotteryRepository.GetAll()
                .Where(s => !s.IsHidden && (s.Name == name || s.Name == trimmed))
                .Select(s => new { s.Id, s.Name, MatchesRaw = s.Name == name, MatchesTrimmed = s.Name == trimmed })
                .ToListAsync();
            // Database collations can equate different spellings, so rank exact spellings in memory.
            var lottery = candidates.FirstOrDefault(s => s.Name == name)
                ?? candidates.FirstOrDefault(s => s.Name == trimmed)
                ?? candidates.FirstOrDefault(s => s.MatchesRaw)
                ?? candidates.FirstOrDefault(s => s.MatchesTrimmed);
            return (int?)lottery?.Id;
        }

        [HttpPost]
        public Task<ActionResult<Result>> EditAddInforAsync(EditAddInforViewModel model) =>
            SavePartAsync(model, Operation.EstablishAddInfor);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditImagesViewModel>> EditImagesAsync(int Id) =>
            ReadPartAsync<EditImagesViewModel>(Id, Operation.EstablishImages);

        [HttpPost]
        public Task<ActionResult<Result>> EditImagesAsync(EditImagesViewModel model) =>
            SavePartAsync(model, Operation.EstablishImages);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditRelevancesViewModel>> EditRelevances(int Id) =>
            ReadPartAsync<EditRelevancesViewModel>(Id, Operation.EstablishRelevances);

        private Task PrepareRelevancesAsync(EditRelevancesViewModel model) =>
            EntryEditNames.PrepareAsync(model, _entryRepository.GetAll().Select(e => e.Name),
                _articleRepository.GetAll().Select(a => a.Name), _videoRepository.GetAll().Select(v => v.Name));

        [HttpPost]
        public Task<ActionResult<Result>> EditRelevances(EditRelevancesViewModel model) =>
            SavePartAsync(model, Operation.EstablishRelevances);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditMainPageViewModel>> EditMainPageAsync(int Id) =>
            ReadPartAsync<EditMainPageViewModel>(Id, Operation.EstablishMainPage);

        [HttpPost]
        public Task<ActionResult<Result>> EditMainPageAsync(EditMainPageViewModel model) =>
            SavePartAsync(model, Operation.EstablishMainPage);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditEntryTagViewModel>> EditTags(int Id) =>
            ReadPartAsync<EditEntryTagViewModel>(Id, Operation.EstablishTags);

        [HttpPost]
        public Task<ActionResult<Result>> EditTagsAsync(EditEntryTagViewModel model) =>
            SavePartAsync(model, Operation.EstablishTags);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditAudioViewModel>> EditAudioAsync(int Id) =>
            ReadPartAsync<EditAudioViewModel>(Id, Operation.EstablishAudio);

        [HttpPost]
        public Task<ActionResult<Result>> EditAudioAsync(EditAudioViewModel model) =>
            SavePartAsync(model, Operation.EstablishAudio);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditEntryWebsiteViewModel>> EditWebsiteAsync(int Id) =>
            ReadPartAsync<EditEntryWebsiteViewModel>(Id, Operation.EstablishWebsite);

        [HttpPost]
        public Task<ActionResult<Result>> EditWebsiteAsync(EditEntryWebsiteViewModel model) =>
            SavePartAsync(model, Operation.EstablishWebsite);

        [HttpPost]
        public Task<ActionResult<Result>> EstablishEntryAsync(EstablishEntryViewModel model) =>
            CreateEntryAsync(model, null);

        private async Task<ActionResult<Result>> CreateEntryAsync(EstablishEntryViewModel model, Entry game, bool batch = false)
        {
            try
            {
                //获取当前用户ID
                var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
                //检查是否超过编辑上限
                if (await _examineRepository.CountAsync(s => s.ApplicationUserId == user.Id && s.IsPassed == null) > ToolHelper.MaxEditorCount)
                {
                    return new Result { Successful = false, Error = "当前已超过最大待审核编辑数目，请等待审核通过后继续编辑，长时间未更新请联系管理员" };
                }
                if (model?.Main == null)
                {
                    return new Result { Successful = false, Error = "必须填写词条名称" };
                }
                var validation = EntryEditNames.Prepare(model.Main);
                if (!validation.Successful)
                {
                    return validation;
                }
                //判断名称是否重复
                if (await _entryRepository.FirstOrDefaultAsync(s => s.Name == model.Main.Name) != null)
                {
                    return new Result { Error = "该词条的名称与其他词条重复", Successful = false };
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
                //检查是否重复
                foreach (var item in model.Audio.Audio)
                {
                    if (model.Audio.Audio.Count(s => s.Url == item.Url) > 1)
                    {
                        return new Result { Error = $"{item.Name} 与其他音频重复了，链接：{item.Url}", Successful = false };

                    }
                }
                //检查是否重复
                foreach (var item in model.Website.Images)
                {
                    if (model.Website.Images.Count(s => s.Image == item.Image && s.Type == item.Type) > 1)
                    {
                        return new Result { Error = "相同类型的图片链接不能重复，重复的链接：" + item.Image, Successful = false };

                    }
                }

                var newEntry = new Entry { Type = model.Main.Type };
                var tagError = await PrepareTags(newEntry, model.Tags);
                if (tagError != null) return tagError;

                await PrepareRelevancesAsync(model.Relevances);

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

                //视频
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
                var videos = await _videoRepository.GetAll().Where(s => videoIds.Contains(s.Id)).ToListAsync();
                //检查预约关联抽奖是否存在
                validation = await EntryEditNames.PrepareAsync(model.AddInfor, _entryRepository.GetAll().Select(e => e.Name));
                if (!validation.Successful)
                {
                    return validation;
                }
                var lotteryId = await FindBookingLotteryIdAsync(model.AddInfor.Booking.LotteryName);
                if (lotteryId == null)
                {
                    return new Result { Successful = false, Error = "预约关联抽奖不存在" };
                }

                await _entryService.SetDataFromEditAddInforViewModelAsync(newEntry, model.AddInfor, lotteryId.Value);
                _entryService.SetDataFromEditImagesViewModel(newEntry, model.Images);
                _entryService.SetDataFromEditMainPageViewModel(newEntry, model.MainPage);
                _entryService.SetDataFromEditMainViewModel(newEntry, model.Main);
                if (game != null && entries.All(e => e.Id != game.Id)) entries.Add(game);
                _entryService.SetDataFromEditRelevancesViewModel(newEntry, model.Relevances, entries, articles, videos);
                _entryService.SetDataFromEditAudioViewModel(newEntry, model.Audio);
                _entryService.SetDataFromEditWebsiteViewModel(newEntry, model.Website);

                var entry = new Entry();
                //获取审核记录
                try
                {
                    entry = await _examineService.AddNewEntryExaminesAsync(newEntry, user, model.Note, updateIntegral: !batch);
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    return new Result { Successful = false, Error = ex.Message };

                }

                //创建词条成功
                return new Result { Successful = true, Error = entry.Id.ToString() };
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Error = "创建词条的过程中发生未知错误，请确保数据格式正确后联系管理员", Successful = false };
            }
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> HiddenEntryAsync(HiddenEntryModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            await _entryRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s=>s.SetProperty(s => s.IsHidden, b => model.IsHidden));

            foreach(var item in model.Ids)
            {
                 _logger.LogInformation("管理员 - {name}({id}){operation}词条 - Id:{entryId}", user.UserName, user.Id, (model.IsHidden ? "隐藏" : "取消隐藏"), item);
            }
           

            return new Result { Successful = true };
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> HideEntryOutlinkAsync(HiddenEntryModel model)
        {
            await _entryRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s=>s.SetProperty(s => s.IsHideOutlink, b => model.IsHidden));
            return new Result { Successful = true };
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> EditEntryPriorityAsync(EditEntryPriorityViewModel model)
        {
            await _entryRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(s => s.Priority, b => b.Priority + model.PlusPriority));
            return new Result { Successful = true };
        }

        [HttpPost]
        public async Task<ActionResult<Result>> RevokeExamine(RevokeExamineModel model)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            var rootId = checked((int)model.Id);
            List<int> lockEntryIds = [rootId];
            if (model.ExamineType == Operation.EstablishMain)
            {
                var pendingId = await _work.Db.Examines.AsNoTracking()
                    .Where(s => s.EntryId == rootId && s.ApplicationUserId == user.Id &&
                        s.Operation == model.ExamineType && s.IsPassed == null)
                    .Select(s => (long?)s.Id)
                    .FirstOrDefaultAsync();
                if (pendingId is long examineId)
                    lockEntryIds = await GameRoleReviews.CascadeEntryIdsAsync(_work.Db, examineId, rootId);
            }
            return await _work.RunAsync(async () =>
            {
                foreach (var id in lockEntryIds) await _work.LockAsync<Entry>(id);
                var examine = await _work.Db.Examines.FirstOrDefaultAsync(s => s.EntryId == model.Id &&
                    s.ApplicationUserId == user.Id && s.Operation == model.ExamineType && s.IsPassed == null);
                if (examine == null) return new Result { Error = "找不到目标审核记录" };
                var children = await GameRoleReviews.PendingChildrenAsync(_work.Db, examine);
                _work.Db.Examines.RemoveRange(children);
                _work.Db.Examines.Remove(examine);
                return new Result { Successful = true };
            }, r => r.Successful);
        }

        /// <summary>
        /// 获取输入提示
        /// </summary>
        /// <returns></returns>
        [HttpGet("{type}")]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<string>>> GetAllEntriesAsync(EntryType type)
        {
            return await _entryRepository.GetAll().AsNoTracking().Where(s => s.Type == type && s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Name).ToArrayAsync();
        }

        /// <summary>
        /// 获取所有词条名称ID对
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<NameIdPairModel>>> GetAllEntriesIdNameAsync()
        {
            return await _entryRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false).Select(s => new NameIdPairModel { Name = s.Name, Id = s.Id }).ToArrayAsync();
        }

        /// <summary>
        /// 获取所有词条主图
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<string>> GetAllEntryMainImagesAsync()
        {
            var model = new List<KeyValuePair<string, string>>();
            model.AddRange(await _entryRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false && string.IsNullOrWhiteSpace(s.MainPicture) == false)
               .Select(s => new KeyValuePair<string, string>("Entry_" + s.Id, s.MainPicture))
               .ToListAsync());
            model.AddRange(await _articleRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false && string.IsNullOrWhiteSpace(s.MainPicture) == false)
               .Select(s => new KeyValuePair<string, string>("Article_" + s.Id, s.MainPicture))
               .ToListAsync());
            model.AddRange(await _peripheryRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false && string.IsNullOrWhiteSpace(s.MainPicture) == false)
               .Select(s => new KeyValuePair<string, string>("Periphery_" + s.Id, s.MainPicture))
               .ToListAsync());
            var result = "Key,Value\n";
            foreach (var item in model)
            {
                result += (item.Key + "," + item.Value + "\n");
            }
            return result;
        }

        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<EntryEditRecordPreview>> GetEntryEditRecordPreview(
            int id,
            [FromServices] IRankService rankService,
            [FromServices] IRepository<ApplicationUser, string> users,
            CancellationToken cancellationToken)
        {
            var entries = _entryRepository.GetAll().AsNoTracking().Where(entry => entry.Id == id);
            if (_userService.CheckCurrentUserRole("Editor") && HttpContext.User.Claims.GetUserId() is { Length: > 0 } userId)
            {
                var editor = users.GetAll().Where(user => user.Id == userId);
                entries = entries.Where(entry => !entry.IsHidden || editor.Any());
            }
            else
            {
                entries = entries.Where(entry => !entry.IsHidden);
            }

            if (!await entries.AnyAsync(cancellationToken))
            {
                return NotFound("该词条不存在");
            }

            var records = _examineRepository.GetAll().AsNoTracking()
                .Where(record => record.EntryId == id && record.IsPassed == true
                    && record.ApplicationUser.UserName != "看板娘");
            var totalCount = await records.CountAsync(cancellationToken);
            if (totalCount == 0)
            {
                return new EntryEditRecordPreview(0, []);
            }

            var latest = await records.OrderByDescending(record => record.ApplyTime)
                .ThenByDescending(record => record.Id)
                .Take(EntryEditRecordPreview.PageSize)
                .Select(record => new
                {
                    record.Id,
                    record.ApplyTime,
                    record.Operation,
                    record.ApplicationUserId,
                    record.ApplicationUser.UserName,
                    record.ApplicationUser.PhotoPath,
                })
                .ToListAsync(cancellationToken);
            if (latest.Count == 0)
            {
                return new EntryEditRecordPreview(0, []);
            }

            var ranks = await rankService.GetVisibleUserRanksAsync(
                latest.Select(record => record.ApplicationUserId).Distinct().ToArray(), cancellationToken);

            return new EntryEditRecordPreview(totalCount, latest.Select(record => new EntryEditRecordItem(
                record.Id,
                record.ApplyTime,
                record.Operation,
                record.UserName,
                _appHelper.GetImagePath(record.PhotoPath, "user.png"),
                ranks[record.ApplicationUserId].Where(rank => rank.Name != "编辑者").ToList())).ToList());
        }

        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<EditEntryInforBindModel>> GetEntryEditInforBindModelAsync(int id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var model = new EditEntryInforBindModel
            {
                Id = id
            };
            //获取完善度
            model.PerfectionInfor = await _perfectionService.GetEntryPerfection(id);
            if (model.PerfectionInfor == null)
            {
                return NotFound("该词条不存在");
            }
            //获取完善度列表
            model.PerfectionChecks = await _perfectionService.GetEntryPerfectionCheckList(model.PerfectionInfor.Id);
            //获取编辑记录
            model.Examines = await _examineService.GetExaminesToNormalListAsync(_examineRepository.GetAll().Where(s => s.EntryId == id && (s.IsPassed == true || (user != null && s.IsPassed == null && s.ApplicationUserId == user.Id))), true);
            model.Examines = model.Examines.OrderByDescending(s => s.ApplyTime).ToList();
            //获取编辑状态
            model.State = await _entryService.GetEntryEditState(user, id);
            //是否监视
            if (user != null)
            {
                model.IsInMonitor = await _editRecordService.CheckObjectIsInUserMonitor(user, id);

            }

            return model;
        }

        /// <summary>
        /// 获取编辑记录概览
        /// </summary>
        /// <param name="contrastId">要对比的编辑记录</param>
        /// <param name="currentId">当前最新的编辑记录</param>
        /// <returns></returns>
        [HttpGet("{contrastId}/{currentId}")]
        [AllowAnonymous]
        public async Task<ActionResult<EntryContrastEditRecordViewModel>> GetContrastEditRecordViewsAsync(long contrastId, long currentId)
        {
            var contrastExamine = contrastId > 0
                ? await _examineRepository.FirstOrDefaultAsync(s => s.Id == contrastId)
                : null;
            var currentExamine = await _examineRepository.FirstOrDefaultAsync(s => s.Id == currentId);

            if (currentExamine == null || currentExamine.EntryId == null
                || (contrastId > 0 && (contrastExamine == null || contrastExamine.EntryId != currentExamine.EntryId)))
            {
                return NotFound("编辑记录Id不正确");
            }
            if (currentExamine.IsPassed != true || (contrastId > 0 && contrastExamine.IsPassed != true))
            {
                return BadRequest("请选择已通过的编辑记录");
            }

            var result = await _recordHistory.CompareAsync<EntryIndexViewModel>(currentExamine, contrastId);
            if (!result.Success)
            {
                return BadRequest(result.Error);
            }

            var model = new EntryContrastEditRecordViewModel
            {
                ContrastId = contrastId,
                CurrentId = currentId,
                ContrastModel = result.Before,
                CurrentModel = result.After,
            };

            return model;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<GameCGModel>>> GetGameCGsAsync()
        {
            var entryIds = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.Pictures)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.Pictures.Count > 3)
                .Select(s => s.Id).ToListAsync();

            entryIds = entryIds.Random().Take(20).ToList();

            var entries = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.Pictures)
                .Where(s=> entryIds.Contains(s.Id))
                .Select(item => new GameCGModel
                {
                    Id = item.Id,
                    Name = item.DisplayName,
                    Pictures = item.Pictures.Select(s => new EditImageAloneModel
                    {
                        Note = s.Note,
                        Image = s.Url
                    }).ToList()
                })
                .ToListAsync();

            return entries;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<GameRoleModel>>> GetGameRolesAsync()
        {
            var entryIds = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false && s.Type == EntryType.Game
                        && s.EntryRelationFromEntryNavigation.Count(s => s.ToEntryNavigation.Type == EntryType.Role && string.IsNullOrWhiteSpace(s.ToEntryNavigation.MainPicture) == false) > 4)
                .Select(s => s.Id).ToListAsync();

            entryIds = entryIds.Random().Take(40).ToList();

            var entries = await _entryRepository.GetAll().AsNoTracking()
                .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                 .Where(s => entryIds.Contains(s.Id))
                .Select(s => new
                {
                    s.Id,
                    s.DisplayName,
                    s.MainPicture,
                    Roles = s.EntryRelationFromEntryNavigation.Where(s => s.ToEntryNavigation.Type == EntryType.Role).Select(s => s.ToEntryNavigation)
                })
                .ToListAsync();

            var model = new List<GameRoleModel>();

            foreach (var item in entries)
            {
                var temp = new GameRoleModel
                {
                    Name = item.DisplayName,
                    Id = item.Id,
                    Image = _appHelper.GetImagePath(item.MainPicture, "app.png")
                };
                foreach (var infor in item.Roles)
                {
                    var infor1 = _appHelper.GetEntryInforTipViewModel(infor);
                    temp.Roles.Add(infor1);
                }

                model.Add(temp);
            }

            return model;
        }

        [AllowAnonymous]
        [HttpGet("{name}")]
        public async Task<ActionResult<int>> GetId(string name)
        {
            var name_ = ToolHelper.Base64DecodeName(name);
            return await _entryRepository.GetAll().AsNoTracking().Where(s => s.Name == name_).Select(s => s.Id).FirstOrDefaultAsync();
        }

        /// <summary>
        /// 获取每月发布的游戏
        /// </summary>
        /// <param name="year"></param>
        /// <param name="month"></param>
        /// <param name="mode"></param>
        /// <param name="aiMode">AI内容模式</param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<EntryInforTipViewModel>>> GetPublishGamesByTime([FromQuery]int year, [FromQuery]int month, [FromQuery] int mode = 0, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            DateTime time = DateTime.Now.ToCstTime();

            if(month==0)
            {
                month = time.Month;
            }
            if (year == 0)
            {
                year = time.Year;
            }

            // mode=1：按游戏最新Demo/EA日期筛选
            if (mode == 1)
            {
                var aiIds = aiMode == AiContentMode.Mask
                    ? await _aiContentService.GetAiGameIdsAsync()
                    : null;
                var demoAiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                    ? await _aiContentService.QueryAiGameIdsAsync()
                    : null;
                var gamesByDemoQuery = _entryRepository.GetAll().AsNoTracking()
                    .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                    .Where(s => s.Type == EntryType.Game)
                    .Where(s => s.Releases.Any(s => (s.Type == GameReleaseType.Demo || s.Type == GameReleaseType.EA) && s.Time != null))
                    .Select(s => new
                    {
                        Entry = s,
                        LatestDemoTime = s.Releases
                            .Where(r => (r.Type == GameReleaseType.Demo || r.Type == GameReleaseType.EA) && r.Time != null)
                            .OrderByDescending(r => r.Time)
                            .Select(r => r.Time)
                            .FirstOrDefault()
                    })
                    .Where(s => s.LatestDemoTime != null && s.LatestDemoTime.Value.Year == year && s.LatestDemoTime.Value.Month == month);
                gamesByDemoQuery = aiMode switch
                {
                    AiContentMode.Hide => gamesByDemoQuery.Where(s => !demoAiGameQuery.Contains(s.Entry.Id)),
                    AiContentMode.Only => gamesByDemoQuery.Where(s => demoAiGameQuery.Contains(s.Entry.Id)),
                    _ => gamesByDemoQuery,
                };
                var gamesByDemo = await gamesByDemoQuery.ToListAsync();

                var demoModel = new List<EntryInforTipViewModel>();
                foreach (var item in gamesByDemo)
                {
                    var entry = _appHelper.GetEntryInforTipViewModel(item.Entry);
                    entry.PublishTime = item.LatestDemoTime;
                    entry.IsAiGenerated = aiMode == AiContentMode.Mask && aiIds.Contains(item.Entry.Id);
                    demoModel.Add(entry);
                }

                return demoModel;
            }

            var publishAiIds = aiMode == AiContentMode.Mask
                ? await _aiContentService.GetAiGameIdsAsync()
                : null;
            var aiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                ? await _aiContentService.QueryAiGameIdsAsync()
                : null;
            var gamesQuery = _entryRepository.GetAll().AsNoTracking()
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                .Where(s => s.Type == EntryType.Game)
                .Where(s => s.PubulishTime != null && s.PubulishTime.Value.Year == year && s.PubulishTime.Value.Month == month)
                .Where(s => s.Releases.Any(s => s.Time != null && s.Type == GameReleaseType.Official))
                .Where(s => string.IsNullOrWhiteSpace(s.Releases.OrderBy(s => s.Time).First(s => s.Time != null && s.Type == GameReleaseType.Official).TimeNote) || s.PubulishTime < time);
            gamesQuery = _aiContentService.ApplyGameFilter(gamesQuery, aiMode, aiGameQuery);
            var games = await gamesQuery.ToListAsync();

            var model = new List<EntryInforTipViewModel>();
            foreach(var item in games)
            {
                var entry = _appHelper.GetEntryInforTipViewModel(item);
                entry.IsAiGenerated = aiMode == AiContentMode.Mask && publishAiIds.Contains(item.Id);
                model.Add(entry);
            }

            return model;
        }

        /// <summary>
        /// 获取每月角色生日
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<RoleBrithdayViewModel>>> GetRoleBirthdaysByTime([FromQuery] int month,[FromQuery] int day)
        {
            return await _entryService.GetBirthdayRoles(month,day);
        }

        /// <summary>
        /// 获取 发布游戏时间轴
        /// </summary>
        /// <param name="groupId"></param>
        /// <param name="afterTime"></param>
        /// <param name="beforeTime"></param>
        /// <param name="mode"></param>
        /// <param name="aiMode">AI内容模式</param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<PublishGamesTimelineModel>>> GetPublishGamesTimeline([FromQuery] int groupId, [FromQuery] long afterTime, [FromQuery] long beforeTime, [FromQuery] int mode = 0, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            DateTime after = DateTime.MinValue;
            DateTime before = DateTime.MaxValue;

            if (afterTime!=0)
            {
                after = afterTime.ToString().TransTime();       
            }
            if(beforeTime!=0)
            {
                before = beforeTime.ToString().TransTime();
            }

            DateTime time = DateTime.Now.ToCstTime();

            // mode=1：按游戏最新Demo/EA日期筛选
            if (mode == 1)
            {
                var aiIds = aiMode == AiContentMode.Mask
                    ? await _aiContentService.GetAiGameIdsAsync()
                    : null;
                var demoAiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                    ? await _aiContentService.QueryAiGameIdsAsync()
                    : null;
                var gamesByDemoQuery = _entryRepository.GetAll().AsNoTracking()
                    .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                    .Where(s => s.Type == EntryType.Game)
                    .Where(s => groupId == 0 || s.EntryStaffFromEntryNavigation.Any(s => s.PositionGeneral == PositionGeneralType.ProductionGroup && s.ToEntry == groupId))
                    .Where(s => s.Releases.Any(s => (s.Type == GameReleaseType.Demo || s.Type == GameReleaseType.EA) && s.Time != null))
                    .Select(s => new
                    {
                        Entry = s,
                        LatestDemoRelease = s.Releases
                            .Where(r => (r.Type == GameReleaseType.Demo || r.Type == GameReleaseType.EA) && r.Time != null)
                            .OrderByDescending(r => r.Time)
                            .Select(r => new
                            {
                                r.Time,
                                r.TimeNote
                            })
                            .FirstOrDefault()
                    })
                    .Where(s => s.LatestDemoRelease != null
                        && s.LatestDemoRelease.Time != null
                        && s.LatestDemoRelease.Time.Value.Date > after
                        && s.LatestDemoRelease.Time.Value.Date < before);
                gamesByDemoQuery = aiMode switch
                {
                    AiContentMode.Hide => gamesByDemoQuery.Where(s => !demoAiGameQuery.Contains(s.Entry.Id)),
                    AiContentMode.Only => gamesByDemoQuery.Where(s => demoAiGameQuery.Contains(s.Entry.Id)),
                    _ => gamesByDemoQuery,
                };
                var gamesByDemo = await gamesByDemoQuery.OrderByDescending(s => s.LatestDemoRelease.Time).ToListAsync();

                var demoModel = new List<PublishGamesTimelineModel>();
                foreach (var item in gamesByDemo)
                {
                    var entry = new PublishGamesTimelineModel();
                    entry.SynchronizationProperties(_appHelper.GetEntryInforTipViewModel(item.Entry));
                    entry.Thumbnail = item.Entry.Thumbnail;
                    entry.PublishTime = item.LatestDemoRelease?.Time;
                    entry.PublishTimeNote = item.LatestDemoRelease?.TimeNote;
                    entry.IsAiGenerated = aiMode == AiContentMode.Mask && aiIds.Contains(item.Entry.Id);
                    demoModel.Add(entry);
                }

                return demoModel;
            }

            var timelineAiIds = aiMode == AiContentMode.Mask
                ? await _aiContentService.GetAiGameIdsAsync()
                : null;
            var aiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                ? await _aiContentService.QueryAiGameIdsAsync()
                : null;
            IQueryable<Entry> timelineQuery = _entryRepository.GetAll().AsNoTracking()
                .Include(s=>s.Releases)
                .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                .Where(s => s.Type == EntryType.Game)
                .Where(s=>groupId==0||s.EntryStaffFromEntryNavigation.Any(s=>s.PositionGeneral== PositionGeneralType.ProductionGroup&&s.ToEntry==groupId))
                .Where(s => s.PubulishTime != null && s.PubulishTime.Value.Date> after && s.PubulishTime.Value.Date< before)
                .Where(s => s.Releases.Any(s => s.Time != null && s.Type == GameReleaseType.Official))
                .Where(s => string.IsNullOrWhiteSpace(s.Releases.OrderBy(s => s.Time).First(s => s.Time != null && s.Type == GameReleaseType.Official).TimeNote) || s.PubulishTime < time)
                .OrderByDescending(s=>s.PubulishTime);
            timelineQuery = _aiContentService.ApplyGameFilter(timelineQuery, aiMode, aiGameQuery);
            var games = await timelineQuery.ToListAsync();

            var model = new List<PublishGamesTimelineModel>();
            foreach (var item in games)
            {
                var entry = new PublishGamesTimelineModel();
                entry.SynchronizationProperties(_appHelper.GetEntryInforTipViewModel(item));
                entry.Thumbnail = item.Thumbnail;
                entry.IsAiGenerated = aiMode == AiContentMode.Mask && timelineAiIds.Contains(item.Id);

                entry.PublishTimeNote= item.Releases.OrderBy(s=>s.Time).FirstOrDefault(s =>s.Type== GameReleaseType.Official)?.TimeNote;

                model.Add(entry);
            }

            return model;
        }

        /// <summary>
        /// 列出所有词条基础信息类型
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<EntryInformationTypeOverviewModel, EntryInformationTypeSortField>> ListEntryInformationTypes(QueryParameterModel<EntryInformationTypeSortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<EntryInformationType, EntryInformationTypeSortField>(_entryInformationTypeRepository.GetAll().AsSingleQuery(), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || ( s.Name.Contains(model.SearchText) || s.Description.Contains(model.SearchText)), ListEntryInformationTypesSorting);

            return new QueryResultModel<EntryInformationTypeOverviewModel, EntryInformationTypeSortField>
            {
                Items = await items.Select(s => new EntryInformationTypeOverviewModel
                {
                    Icon= s.Icon,
                    IsHidden= s.IsHidden,
                    Name= s.Name,
                    Types = s.Types.ToList(),
                    Description = s.Description,
                    Id = s.Id,
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }

        /// <summary>
        /// 获取词条基础信息类型编辑模型
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<EntryInformationTypeEditModel>> EditEntryInformationType(long id)
        {
            var item = await _entryInformationTypeRepository.GetAll()
              .FirstOrDefaultAsync(s => s.Id == id);

            if (item == null)
            {
                return NotFound("找不到目标词条基础信息类型");
            }

            var model = new EntryInformationTypeEditModel
            {
                Icon = item.Icon,
                IsHidden = item.IsHidden,
                Name = item.Name,
                Types = item.Types.ToList(),
                Description = item.Description,
                Id = item.Id,
            };

            return model;
        }

        /// <summary>
        /// 编辑词条基础信息类型
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<Result> EditEntryInformationType(EntryInformationTypeEditModel model)
        {

            EntryInformationType item = null;
            if (model.Id == 0)
            {
                item = await _entryInformationTypeRepository.InsertAsync(new EntryInformationType
                {
                    Icon = model.Icon,
                    IsHidden = model.IsHidden,
                    Name = model.Name,
                    Types = model.Types.ToArray(),
                    Description = model.Description,
                });
                model.Id = item.Id;
                _entryInformationTypeRepository.Clear();
            }

            item = await _entryInformationTypeRepository.GetAll()
                .FirstOrDefaultAsync(s => s.Id == model.Id);


            if (item == null)
            {
                return new Result { Successful = false, Error = "目标不存在" };
            }



            //基本信息

            item.Name = model.Name;
            item.Icon = model.Icon;
            item.Description = model.Description;
            item.IsHidden = model.IsHidden;
            item.Types = model.Types.ToArray();

            //保存
            await _entryInformationTypeRepository.UpdateAsync(item);


            return new Result { Successful = true };
        }

        /// <summary>
        /// 获取对应类型词条的基础信息类型列表
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<List<EditInformationModel>> GetEditInformationModelList(int type)
        {
            return (await _entryInformationTypeRepository.GetAll()
                             .Where(s => s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false)
                             .ToListAsync())
                             .Where(s => s.Types.Contains((EntryType)type))
                             .Select(s => new EditInformationModel
                             {
                                 Description = s.Description,
                                 Icon = s.Icon,
                                 Name = s.Name,
                             }).ToList();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<EntryOverviewModel, EntrySortField>> List(QueryParameterModel<EntrySortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<Entry, EntrySortField>(_entryRepository.GetAll().AsSingleQuery().Where(s=>string.IsNullOrWhiteSpace(s.Name)==false), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Name.Contains(model.SearchText)), ListSorting);

            return new QueryResultModel<EntryOverviewModel, EntrySortField>
            {
                Items = await items.Select(s => new EntryOverviewModel
                {
                    Id = s.Id,
                    Name = s.Name,
                    IsHidden = s.IsHidden,
                    CanComment = s.CanComment ?? true,
                    Priority = s.Priority,
                    Type = s.Type,
                    IsHideOutlink = s.IsHideOutlink,
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }
    }
}
