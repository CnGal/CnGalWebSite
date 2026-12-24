using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Peripheries;
using CnGalWebSite.APIServer.Application.Users;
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
using CnGalWebSite.DataModel.ViewModel.Peripheries;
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
using System.Threading.Tasks;
using Result = CnGalWebSite.DataModel.Model.Result;

namespace CnGalWebSite.APIServer.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/peripheries/[action]")]
    public class PeripheriesAPIController : SectionEditController<Periphery, CreatePeripheryViewModel>
    {
        private static readonly SortMap<Periphery, PeripherySortField> ListSorting =
            new SortMap<Periphery, PeripherySortField>(PeripherySortField.Id, PeripherySortField.Id)
            .Add(PeripherySortField.Id, s => s.Id)
            .Add(PeripherySortField.Name, s => s.Name)
            .Add(PeripherySortField.IsHidden, s => s.IsHidden)
            .Add(PeripherySortField.Priority, s => s.Priority)
            .Add(PeripherySortField.LastEditTime, s => s.LastEditTime)
            .Add(PeripherySortField.CanComment, s => s.CanComment ?? true)
            .Add(PeripherySortField.Type, s => s.Type)
            .Add(PeripherySortField.Category, s => s.Category);


        
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<Periphery, long> _peripheryRepository;
        private readonly IRepository<PeripheryRelevanceUser, long> _userOwnedPeripheryRepository;
        private readonly IRepository<ApplicationUser, string> _userRepository;
        private readonly IAppHelper _appHelper;
        private readonly IExamineService _examineService;
        private readonly IPeripheryService _peripheryService;
        private readonly IEntryService _entryService;
        private readonly IEditRecordService _editRecordService;
        private readonly IUserService _userService;
        private readonly IQueryService _queryService;
        private readonly IAiContentService _aiContentService;

        private readonly RecordHistoryService _recordHistory;

        public PeripheriesAPIController(IPeripheryService peripheryService, IEntryService entryService, IEditRecordService editRecordService, IQueryService queryService,
        IRepository<PeripheryRelevanceUser, long> userOwnedPeripheryRepository, IUserService userService, IRepository<ApplicationUser, string> userRepository,
        IExamineService examineService, IAppHelper appHelper, IRepository<Entry, int> entryRepository, IRepository<Periphery, long> peripheryRepository, IRepository<Examine, long> examineRepository, RecordHistoryService recordHistory, IAiContentService aiContentService, EditRecordUnitOfWork work)
            : base(work, appHelper, editRecordService, EditLayout.Periphery)
        {
            
            _entryRepository = entryRepository;
            _examineRepository = examineRepository;
            _appHelper = appHelper;
            _examineService = examineService;
            _peripheryRepository = peripheryRepository;
            _peripheryService = peripheryService;
            _userOwnedPeripheryRepository = userOwnedPeripheryRepository;
            _entryService = entryService;
            _editRecordService = editRecordService;
            _userService = userService;
            _userRepository = userRepository;
            _queryService = queryService;
            _recordHistory = recordHistory;
            _aiContentService = aiContentService;
        }


        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<PeripheryViewModel>> GetPeripheryViewAsync(long id, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //通过Id获取周边
            var periphery = await _peripheryRepository.GetAll()
                .Include(s => s.Pictures)
                .Include(s => s.Examines)
                .Include(s => s.RelatedEntries).ThenInclude(s => s.RelatedPeripheries)
                .Include(s => s.PeripheryRelationFromPeripheryNavigation).ThenInclude(s => s.ToPeripheryNavigation).ThenInclude(s => s.PeripheryRelationFromPeripheryNavigation).ThenInclude(s => s.ToPeripheryNavigation)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (periphery == null)
            {
                return NotFound();
            }
            //判断当前是否隐藏
            if (periphery.IsHidden == true)
            {
                if (user == null || _userService.CheckCurrentUserRole( "Editor") != true)
                {
                    return NotFound();
                }
            }


            var states = user == null ? null :
                await SectionQuery.ReadAsync(_examineRepository.GetAll(), EditLayout.Periphery, periphery.Id, user.Id);
            if (states != null)
            {
                foreach (var section in EditLayout.Periphery.Sections)
                    if (states[section.Operation] == EditState.Preview)
                        await _peripheryService.UpdatePeripheryDataAsync(periphery, states.Pending(section.Operation));
            }

            //建立视图模型
            var model = _peripheryService.GetPeripheryViewModel(periphery);
            model.Entries = await _aiContentService.ApplyToEntryCardsAsync(model.Entries, aiMode, HttpContext.RequestAborted);


            if (states != null)
            {
                model.MainState = states[Operation.EditPeripheryMain];
                model.ImagesState = states[Operation.EditPeripheryImages];
                model.RelatedEntriesState = states[Operation.EditPeripheryRelatedEntries];
                model.RelatedPeripheriesState = states[Operation.EditPeripheryRelatedPeripheries];
            }

            //获取所有关联词条
            var entries = periphery.RelatedEntries;


            //获取所有关联周边
            var peripheries = periphery.PeripheryRelationFromPeripheryNavigation.Select(s => s.ToPeripheryNavigation);

            //获取用户收集的周边
            var ownedPeripheries = new List<long>();
            if (user != null)
            {
                ownedPeripheries = await _userOwnedPeripheryRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && s.Periphery.IsHidden == false).Select(s => s.PeripheryId).ToListAsync();
            }
            //根据关联词条初始化周边集合
            foreach (var item in entries)
            {
                model.PeripheryOverviewModels.Add(_peripheryService.GetGameOverviewPeripheryListModel(user, item, ownedPeripheries, false));
            }
            //根据关联周边初始化周边集合
            if (periphery.Type != PeripheryType.Set)
            {
                foreach (var item in peripheries)
                {
                    model.PeripheryOverviewModels.Add(_peripheryService.GetGameOverviewPeripheryListModel(user, item, ownedPeripheries, false));
                }
            }
            else
            {
                model.PeripheryOverviewModels.Add(_peripheryService.GetGameOverviewPeripheryListModel(user, periphery, ownedPeripheries, false));
            }

            //增加阅读人数
            _peripheryRepository.Clear();
            await _peripheryRepository.GetAll().Where(s => s.Id == id).ExecuteUpdateAsync(s=>s.SetProperty(s => s.ReaderCount, b => b.ReaderCount + 1));

            return model;

        }

        [HttpPost]
        public async Task<ActionResult<Result>> CreatePeripheryAsync(CreatePeripheryViewModel model)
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

                //检查周边是否重名
                if (await _peripheryRepository.GetAll().AnyAsync(s => s.Name == model.Main.Name))
                {
                    return new Result { Successful = false, Error = "该周边的名称与其他周边重复" };
                }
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
                //判断关联是否存在
                var entryIds = new List<int>();

                var entryNames = new List<string>();
                entryNames.AddRange(model.Entries.Games.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
                entryNames.AddRange(model.Entries.Groups.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
                entryNames.AddRange(model.Entries.Staffs.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
                entryNames.AddRange(model.Entries.Roles.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
                try
                {
                    entryIds = await _entryService.GetEntryIdsFromNames(entryNames);
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    return new Result { Successful = false, Error = ex.Message };
                }
                //获取词条
                var entries = await _entryRepository.GetAll().Where(s => entryIds.Contains(s.Id)).ToListAsync();
                var peripheryIds = new List<long>();

                var peripheryNames = new List<string>();
                peripheryNames.AddRange(model.Peripheries.Peripheries.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
                try
                {
                    peripheryIds = await _peripheryService.GetPeripheryIdsFromNames(peripheryNames);
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    return new Result { Successful = false, Error = ex.Message };
                }
                //获取周边
                var peripheries = await _peripheryRepository.GetAll().Where(s => peripheryIds.Contains(s.Id)).ToListAsync();



                var newPeriphery = new Periphery();


                _peripheryService.SetDataFromEditPeripheryMainViewModel(newPeriphery, model.Main);
                _peripheryService.SetDataFromEditPeripheryImagesViewModel(newPeriphery, model.Images);
                _peripheryService.SetDataFromEditPeripheryRelatedEntriesViewModel(newPeriphery, model.Entries, entries);
                _peripheryService.SetDataFromEditPeripheryRelatedPerpheriesViewModel(newPeriphery, model.Peripheries, peripheries);

                var periphery = new Periphery();
                //获取审核记录
                try
                {
                    periphery = await _examineService.AddNewPeripheryExaminesAsync(newPeriphery, user, model.Note);
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    return new Result { Successful = false, Error = ex.Message };

                }

                return new Result { Successful = true, Error = periphery.Id.ToString() };
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Error = "创建周边的过程中发生未知错误，请确保数据格式正确后联系管理员", Successful = false };
            }

        }

        protected override Task<Target> FindTargetAsync(long id) =>
            _peripheryRepository.GetAll().Where(s => s.Id == id && !s.IsHidden)
                .Select(s => new Target(s.Name, null)).SingleOrDefaultAsync();

        protected override Task ReplayAsync(Periphery value, Examine record) => _peripheryService.UpdatePeripheryDataAsync(value, record);

        protected override List<KeyValuePair<object, Operation>> Differences(Periphery before, Periphery after, bool creating) =>
            _peripheryService.ExaminesCompletion(before, after, creating);

        protected override IQueryable<Periphery> EditQuery(long id, Operation? part)
        {
            var query = _peripheryRepository.GetAll().Where(s => s.Id == id && !s.IsHidden);
            if (part is null or Operation.EditPeripheryImages)
                query = query.Include(s => s.Pictures);
            if (part is null or Operation.EditPeripheryRelatedEntries)
                query = query.Include(s => s.RelatedEntries);
            if (part is null or Operation.EditPeripheryRelatedPeripheries)
                query = query.Include(s => s.PeripheryRelationToPeripheryNavigation)
                    .Include(s => s.PeripheryRelationFromPeripheryNavigation).ThenInclude(s => s.ToPeripheryNavigation).ThenInclude(s => s.PeripheryRelationFromPeripheryNavigation);
            return query;
        }

        protected override Task<BaseEditModel> ProjectAsync(Periphery periphery, Operation part) =>
            Task.FromResult<BaseEditModel>(part switch
            {
                Operation.EditPeripheryMain => ProjectMain(periphery),
                Operation.EditPeripheryImages => ProjectImages(periphery),
                Operation.EditPeripheryRelatedEntries => ProjectEntries(periphery),
                Operation.EditPeripheryRelatedPeripheries => ProjectPeripheries(periphery),
                _ => throw new ArgumentOutOfRangeException(nameof(part))
            });

        protected override async Task<Result> PrepareAsync(Periphery value, BaseEditModel input) =>
            input switch
            {
                EditPeripheryMainViewModel model => await PrepareMain(value, model),
                EditPeripheryImagesViewModel model => PrepareImages(value, model),
                EditPeripheryRelatedEntriesViewModel model => await PrepareEntries(value, model),
                EditPeripheryRelatedPeripheriesViewModel model => await PreparePeripheries(value, model),
                _ => throw new ArgumentOutOfRangeException(nameof(input))
            };

        private EditPeripheryMainViewModel ProjectMain(Periphery periphery)
        {
            var model = new EditPeripheryMainViewModel
            {
                Id = periphery.Id,
                Name = periphery.Name,
                DisplayName = periphery.DisplayName,
                BriefIntroduction = periphery.BriefIntroduction,
                MainPicture = _appHelper.GetImagePath(periphery.MainPicture, ""),
                BackgroundPicture = _appHelper.GetImagePath(periphery.BackgroundPicture, ""),
                SmallBackgroundPicture = _appHelper.GetImagePath(periphery.SmallBackgroundPicture, ""),
                Thumbnail = _appHelper.GetImagePath(periphery.Thumbnail, ""),
                Author = periphery.Author,
                Material = periphery.Material,
                Price = periphery.Price,
                PageCount = periphery.PageCount,
                IndividualParts = periphery.IndividualParts,
                Brand = periphery.Brand,
                IsAvailableItem = periphery.IsAvailableItem,
                IsReprint = periphery.IsReprint,
                Size = periphery.Size,
                SongCount = periphery.SongCount,
                Type = periphery.Type,
                Category = periphery.Category,
                SaleLink = periphery.SaleLink,
            };
            return model;
        }

        private async Task<Result> PrepareMain(Periphery newPeriphery, EditPeripheryMainViewModel model)
        {
            model.Name = model.Name?.Trim();
            if (await _peripheryRepository.GetAll().AnyAsync(s => s.Name == model.Name && s.Id != model.Id))
            {
                return new Result { Successful = false, Error = "该周边的名称与其他周边重复" };
            }
            _peripheryService.SetDataFromEditPeripheryMainViewModel(newPeriphery, model);
            return null;
        }

        private EditPeripheryImagesViewModel ProjectImages(Periphery periphery)
        {
            //处理图片
            var Images = new List<EditImageAloneModel>();
            foreach (var item in periphery.Pictures)
            {
                Images.Add(new EditImageAloneModel
                {
                    Image = _appHelper.GetImagePath(item.Url, ""),
                    Modifier = item.Modifier,
                    Note = item.Note
                });
            }
            //根据类别生成首个视图模型
            var model = new EditPeripheryImagesViewModel
            {
                Name = periphery.Name,
                Id = periphery.Id,
                Images = Images
            };

            return model;
        }

        private Result PrepareImages(Periphery newPeriphery, EditPeripheryImagesViewModel model)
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
            _peripheryService.SetDataFromEditPeripheryImagesViewModel(newPeriphery, model);
            return null;
        }

        private EditPeripheryRelatedEntriesViewModel ProjectEntries(Periphery periphery)
        {
            var model = new EditPeripheryRelatedEntriesViewModel { Id = periphery.Id, Name = periphery.Name };

            //处理附加信息
            var roles = new List<RelevancesModel>();
            var staffs = new List<RelevancesModel>();
            var groups = new List<RelevancesModel>();
            var games = new List<RelevancesModel>();

            var entries = periphery.RelatedEntries.Select(s => new
            {
                s.Name,
                s.Type
            })
                .ToList();

            foreach (var item in entries)
            {
                switch (item.Type)
                {
                    case EntryType.Game:
                        games.Add(new RelevancesModel
                        {
                            DisplayName = item.Name
                        });
                        break;
                    case EntryType.Staff:
                        staffs.Add(new RelevancesModel
                        {
                            DisplayName = item.Name
                        });
                        break;
                    case EntryType.ProductionGroup:
                        groups.Add(new RelevancesModel
                        {
                            DisplayName = item.Name
                        });
                        break;
                    case EntryType.Role:
                        roles.Add(new RelevancesModel
                        {
                            DisplayName = item.Name
                        });
                        break;

                }
            }

            model.Roles = roles;
            model.Staffs = staffs;
            model.Groups = groups;
            model.Games = games;

            return model;
        }

        private async Task<Result> PrepareEntries(Periphery newPeriphery, EditPeripheryRelatedEntriesViewModel model)
        {
            var entryIds = new List<int>();
            var entryNames = new List<string>();
            entryNames.AddRange(model.Games.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Groups.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Staffs.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            entryNames.AddRange(model.Roles.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            try
            {
                entryIds = await _entryService.GetEntryIdsFromNames(entryNames);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Successful = false, Error = ex.Message };
            }
            var entries = await _entryRepository.GetAll().Where(s => entryIds.Contains(s.Id)).ToListAsync();
            _peripheryService.SetDataFromEditPeripheryRelatedEntriesViewModel(newPeriphery, model, entries);
            return null;
        }

        private EditPeripheryRelatedPeripheriesViewModel ProjectPeripheries(Periphery periphery)
        {
            var model = new EditPeripheryRelatedPeripheriesViewModel { Id = periphery.Id, Name = periphery.Name };

            //处理附加信息
            var peripheries = new List<RelevancesModel>();

            foreach (var item in periphery.PeripheryRelationFromPeripheryNavigation.Select(s => s.ToPeripheryNavigation))
            {

                peripheries.Add(new RelevancesModel
                {
                    DisplayName = item.Name
                });
            }

            model.Peripheries = peripheries;

            return model;
        }

        private async Task<Result> PreparePeripheries(Periphery newPeriphery, EditPeripheryRelatedPeripheriesViewModel model)
        {
            var peripheryIds = new List<long>();
            var peripheryNames = new List<string>();
            peripheryNames.AddRange(model.Peripheries.Where(s => string.IsNullOrWhiteSpace(s.DisplayName) == false).Select(s => s.DisplayName));
            try
            {
                peripheryIds = await _peripheryService.GetPeripheryIdsFromNames(peripheryNames);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return new Result { Successful = false, Error = ex.Message };
            }
            var peripheries = await _peripheryRepository.GetAll().Where(s => peripheryIds.Contains(s.Id)).ToListAsync();
            _peripheryService.SetDataFromEditPeripheryRelatedPerpheriesViewModel(newPeriphery, model, peripheries);
            return null;
        }

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditPeripheryMainViewModel>> EditMainAsync(long id) =>
            ReadPartAsync<EditPeripheryMainViewModel>(id, Operation.EditPeripheryMain);

        [HttpPost]
        public Task<ActionResult<Result>> EditMainAsync(EditPeripheryMainViewModel model) =>
            SavePartAsync(model, Operation.EditPeripheryMain);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditPeripheryImagesViewModel>> EditImagesAsync(long id) =>
            ReadPartAsync<EditPeripheryImagesViewModel>(id, Operation.EditPeripheryImages);

        [HttpPost]
        public Task<ActionResult<Result>> EditImagesAsync(EditPeripheryImagesViewModel model) =>
            SavePartAsync(model, Operation.EditPeripheryImages);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditPeripheryRelatedEntriesViewModel>> EditRelatedEntries(long id) =>
            ReadPartAsync<EditPeripheryRelatedEntriesViewModel>(id, Operation.EditPeripheryRelatedEntries);

        [HttpPost]
        public Task<ActionResult<Result>> EditRelatedEntries(EditPeripheryRelatedEntriesViewModel model) =>
            SavePartAsync(model, Operation.EditPeripheryRelatedEntries);

        [HttpGet("{id}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public Task<ActionResult<EditPeripheryRelatedPeripheriesViewModel>> EditRelatedPeripheries(long id) =>
            ReadPartAsync<EditPeripheryRelatedPeripheriesViewModel>(id, Operation.EditPeripheryRelatedPeripheries);

        [HttpPost]
        public Task<ActionResult<Result>> EditRelatedPeripheries(EditPeripheryRelatedPeripheriesViewModel model) =>
            SavePartAsync(model, Operation.EditPeripheryRelatedPeripheries);

        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<GameOverviewPeripheryListModel>> GetEntryOverviewPeripheries(int id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            var entry = await _entryRepository.GetAll().Include(s => s.RelatedPeripheries).FirstOrDefaultAsync(s => s.Id == id);

            if (entry == null)
            {
                return NotFound("无法找到Id为" + id + "的词条");
            }
            var ownedPeripheries = new List<long>();
            if (user != null)
            {
                ownedPeripheries = await _userOwnedPeripheryRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && s.Periphery.IsHidden == false).Select(s => s.PeripheryId).ToListAsync();
            }
            return _peripheryService.GetGameOverviewPeripheryListModel(user, entry, ownedPeripheries, true);
        }

        [HttpPost("{id}")]
        public async Task<ActionResult<Result>> CollectPeriphery(long id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var periphery = await _peripheryRepository.FirstOrDefaultAsync(s => s.Id == id);

            if (periphery == null)
            {
                return new Result { Successful = false, Error = "该周边不存在" };
            }

            if (await _userOwnedPeripheryRepository.GetAll().AnyAsync(s => s.PeripheryId == id && s.ApplicationUserId == user.Id))
            {
                return new Result { Successful = false, Error = "这个周边已经被当前用户收集了" };
            }

            await _userOwnedPeripheryRepository.InsertAsync(new PeripheryRelevanceUser
            {
                StartOwnedTime = DateTime.Now.ToCstTime(),
                ApplicationUserId = user.Id,
                PeripheryId = id
            });

            //增加收集人数
            await _peripheryRepository.GetAll().Where(s => s.Id == id).ExecuteUpdateAsync(s=>s.SetProperty(s => s.CollectedCount, b => b.CollectedCount + 1));


            return new Result { Successful = true };
        }


        [HttpPost("{id}")]
        public async Task<ActionResult<Result>> UnCollectPeriphery(long id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var periphery = await _peripheryRepository.FirstOrDefaultAsync(s => s.Id == id);

            if (periphery == null)
            {
                return new Result { Successful = false, Error = "该周边不存在" };
            }

            if (await _userOwnedPeripheryRepository.GetAll().AnyAsync(s => s.PeripheryId == id && s.ApplicationUserId == user.Id) == false)
            {
                return new Result { Successful = false, Error = "这个周边还没有被当前用户收集" };
            }

            await _userOwnedPeripheryRepository.DeleteAsync(s => s.PeripheryId == id && s.ApplicationUserId == user.Id);

            //减少收集人数
            await _peripheryRepository.GetAll().Where(s => s.Id == id).ExecuteUpdateAsync(s=>s.SetProperty(s => s.CollectedCount, b => b.CollectedCount - 1));


            return new Result { Successful = true };
        }

        [HttpPost]
        public async Task<ActionResult<Result>> RevokeExamine(RevokeExamineModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //查找审核
            var examine = await _examineRepository.FirstOrDefaultAsync(s => s.PeripheryId == model.Id && s.ApplicationUserId == user.Id && s.Operation == model.ExamineType && s.IsPassed == null);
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

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> HiddenPeripheryAsync(HiddenPeripheryModel model)
        {
            await _peripheryRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s=>s.SetProperty(s => s.IsHidden, b => model.IsHidden));
            return new Result { Successful = true };
        }

        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<List<GameOverviewPeripheryListModel>>> GetUserOverviewPeripheries(string id)
        {
            //获取当前用户ID
            var user = await _userRepository.FirstOrDefaultAsync(s=>s.Id== id);
            if (user == null)
            {
                return NotFound("无法找到该用户");
            }

            //获取用户拥有的周边的关联词条
            var userOwnedPeripheryEntries = await _userOwnedPeripheryRepository.GetAll().AsNoTracking()
                .Where(s => s.ApplicationUserId == id).Select(s => s.Periphery.RelatedEntries)
                .ToListAsync();
            var temp = new List<int>();
            foreach (var item in userOwnedPeripheryEntries)
            {
                temp.AddRange(item.Select(s => s.Id));
            }
            //去重
            temp = temp.Distinct().ToList();
            var ids = temp;

            //向数据库查询
            var entries = await _entryRepository.GetAll().Include(s => s.RelatedPeripheries).Where(s => ids.Contains(s.Id)).ToListAsync();

            //获取用户拥有的周边Id
            var ownedPeripheries = new List<long>();
            if (user != null)
            {
                ownedPeripheries = await _userOwnedPeripheryRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && s.Periphery.IsHidden == false).Select(s => s.PeripheryId).ToListAsync();
            }


            var model = new List<GameOverviewPeripheryListModel>();
            foreach (var item in entries)
            {
                model.Add(_peripheryService.GetGameOverviewPeripheryListModel(user, item, ownedPeripheries, false));
            }

            return model;
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> EditPeripheryPriorityAsync(EditPeripheryPriorityViewModel model)
        {
            await _peripheryRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s=>s.SetProperty(s => s.Priority, b => b.Priority + model.PlusPriority));

            return new Result { Successful = true };
        }

        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<EditPeripheryInforBindModel>> GetPeripheryEditInforBindModelAsync(long id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var periphery = await _peripheryRepository.FirstOrDefaultAsync(s => s.Id == id);
            if (periphery == null)
            {
                return NotFound("无法找到该周边");
            }
            var model = new EditPeripheryInforBindModel
            {
                Id = id,
                Name = periphery.Name
            };

            //获取编辑记录
            model.Examines = await _examineService.GetExaminesToNormalListAsync(_examineRepository.GetAll().Where(s => s.PeripheryId == id && (s.IsPassed == true || (user != null && s.IsPassed == null && s.ApplicationUserId == user.Id))), true);
            model.Examines = model.Examines.OrderByDescending(s => s.ApplyTime).ToList();
            //获取编辑状态
            model.State = await _peripheryService.GetPeripheryEditState(user, id);

            return model;
        }

        /// <summary>
        /// 获取输入提示
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<string>>> GetAllPeripheriesAsync()
        {
            return await _peripheryRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false).Select(s => s.Name).ToArrayAsync();
        }


        /// <summary>
        /// 获取编辑记录概览
        /// </summary>
        /// <param name="contrastId">要对比的编辑记录</param>
        /// <param name="currentId">当前最新的编辑记录</param>
        /// <returns></returns>
        [HttpGet("{contrastId}/{currentId}")]
        [AllowAnonymous]
        public async Task<ActionResult<PeripheryContrastEditRecordViewModel>> GetContrastEditRecordViewsAsync(long contrastId, long currentId)
        {
            var contrastExamine = contrastId > 0
                ? await _examineRepository.FirstOrDefaultAsync(s => s.Id == contrastId)
                : null;
            var currentExamine = await _examineRepository.FirstOrDefaultAsync(s => s.Id == currentId);

            if (currentExamine == null || currentExamine.PeripheryId == null
                || (contrastId > 0 && (contrastExamine == null || contrastExamine.PeripheryId != currentExamine.PeripheryId)))
            {
                return NotFound("编辑记录Id不正确");
            }
            if (currentExamine.IsPassed != true || (contrastId > 0 && contrastExamine.IsPassed != true))
            {
                return BadRequest("请选择已通过的编辑记录");
            }

            var result = await _recordHistory.CompareAsync<PeripheryViewModel>(currentExamine, contrastId);
            if (!result.Success)
            {
                return BadRequest(result.Error);
            }

            var model = new PeripheryContrastEditRecordViewModel
            {
                ContrastId = contrastId,
                CurrentId = currentId,
                ContrastModel = result.Before,
                CurrentModel = result.After,
            };

            return model;
        }

        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<CheckPeripheryIsCollectedModel>> CheckPeripheryIsCollected(long id)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var model = new CheckPeripheryIsCollectedModel();

            //判断该周边是否被收集
            if (user != null)
            {
                model.IsCollected = await _userOwnedPeripheryRepository.GetAll().AnyAsync(s => s.PeripheryId == id && s.ApplicationUserId == user.Id);
            }

            return model;
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<PeripheryOverviewModel, PeripherySortField>> List(QueryParameterModel<PeripherySortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<Periphery, PeripherySortField>(_peripheryRepository.GetAll().AsSingleQuery().Where(s => string.IsNullOrWhiteSpace(s.Name) == false), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Name.Contains(model.SearchText)), ListSorting);

            return new QueryResultModel<PeripheryOverviewModel, PeripherySortField>
            {
                Items = await items.Select(s => new PeripheryOverviewModel
                {
                    Id = s.Id,
                    Name = s.Name,
                    IsHidden = s.IsHidden,
                    Priority = s.Priority,
                    LastEditTime = s.LastEditTime,
                    CanComment = s.CanComment ?? true,
                    Type = s.Type,
                    Category=s.Category
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }

    }
}
