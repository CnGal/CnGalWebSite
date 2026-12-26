using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Messages;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.SteamInfors;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.Application.Users.Dtos;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.Core.Models;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.ExamineModel;
using CnGalWebSite.DataModel.ExamineModel.Users;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Others;
using CnGalWebSite.DataModel.ViewModel.PlayedGames;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.DataModel.ViewModel.Space;
using Markdig;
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
    [Route("api/space/[action]")]
    public class SpaceAPIController : ControllerBase
    {
        private static readonly SortMap<Message, MessageSortField> ListMessagesSorting =
            new SortMap<Message, MessageSortField>(MessageSortField.Id, MessageSortField.Id)
            .Add(MessageSortField.Id, s => s.Id)
            .Add(MessageSortField.Type, s => s.Type)
            .Add(MessageSortField.PostTime, s => s.PostTime)
            .Add(MessageSortField.Text, s => s.Text)
            .Add(MessageSortField.Title, s => s.Title)
            .Add(MessageSortField.UserId, s => s.ApplicationUser.Id)
            .Add(MessageSortField.UserName, s => s.ApplicationUser.UserName)
            .Add(MessageSortField.Link, s => s.Link)
            .Add(MessageSortField.IsReaded, s => s.IsReaded);



        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<UserAddress, long> _userAddressRepository;
        private readonly IRepository<ApplicationUser, long> _userRepository;
        private readonly IRepository<FavoriteObject, long> _favoriteObjectRepository;
        private readonly IRepository<Message, int> _messageRepository;
        private readonly IRepository<SignInDay, long> _signInDayRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IExamineService _examineService;
        private readonly IMessageService _messageService;
        private readonly IUserService _userService;
        private readonly IRankService _rankService;
        private readonly ISteamInforService _steamInforService;
        private readonly IAppHelper _appHelper;
        private readonly IRepository<UserCertification, long> _userCertificationRepository;
        private readonly IEditRecordService _editRecordService;
        private readonly IQueryService _queryService;
        private readonly IRepository<UserIntegral, string> _userIntegralRepository;
        private readonly IRepository<PlayedGame, long> _playedGameRepository;

        private readonly EditRecordUnitOfWork _editWork;

        public SpaceAPIController(IRepository<Message, int> messageRepository, IMessageService messageService, IAppHelper appHelper, IRepository<ApplicationUser, long> userRepository, IRepository<Entry, int> entryRepository, IRepository<Video, long> videoRepository,
         IRepository<SignInDay, long> signInDayRepository, IRepository<Article, long> articleRepository, IUserService userService, IRepository<UserCertification, long> userCertificationRepository, IRepository<PlayedGame, long> playedGameRepository,
        IRepository<Examine, long> examineRepository, IExamineService examineService, IRankService rankService, IRepository<FavoriteObject, long> favoriteObjectRepository, IEditRecordService editRecordService, IRepository<UserAddress, long> userAddressRepository,
        ISteamInforService steamInforService, IQueryService queryService, IRepository<UserIntegral, string> userIntegralRepository, EditRecordUnitOfWork editWork)
        {
            _editWork = editWork;
            _examineRepository = examineRepository;
            _examineService = examineService;
            _appHelper = appHelper;

            _messageService = messageService;
            _messageRepository = messageRepository;
            _userRepository = userRepository;
            _signInDayRepository = signInDayRepository;
            _articleRepository = articleRepository;
            _userService = userService;
            _rankService = rankService;
            _favoriteObjectRepository = favoriteObjectRepository;
            _steamInforService = steamInforService;
            _userCertificationRepository = userCertificationRepository;
            _editRecordService = editRecordService;
            _entryRepository = entryRepository;
            _videoRepository = videoRepository;
            _queryService = queryService;
            _userIntegralRepository = userIntegralRepository;
            _playedGameRepository = playedGameRepository;
            _userAddressRepository = userAddressRepository;
        }

        /// <summary>
        /// 通过Id获取用户的真实数据 
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<UserInforViewModel>> GetUserDataAsync(string id)
        {
            //判断是否为当前登入用户
            var user_ = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var user = await _userRepository.GetAll().AsNoTracking().Where(s => s.Id == id)
                .Include(s => s.SignInDays)
                .Select(s => new ApplicationUser
                {
                    SignInDays = s.SignInDays,
                    Id = s.Id,
                    BackgroundImage = s.BackgroundImage,
                    PhotoPath = s.PhotoPath,
                    UserName = s.UserName,
                    PersonalSignature = s.PersonalSignature,
                    DisplayIntegral = s.DisplayIntegral,
                    SBgImage = s.SBgImage,
                    MBgImage = s.MBgImage,
                    GCoins = s.GCoins
                }).FirstOrDefaultAsync();
            if (user == null)
            {
                return NotFound();
            }

            //判断是否为当前用户 是则加载待审核信息
            if (user_ != null && user_.Id == user.Id)
            {
                var examines = await _examineRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && s.IsPassed == null)
               .Select(n => new Examine { Operation = n.Operation, Context = n.Context })
               .ToListAsync();

                var examine1 = examines.Find(s => s.Operation == Operation.UserMainPage && s.IsPassed == null);
                if (examine1 != null)
                {
                    await _userService.UpdateUserData(user, examine1);
                }
                examine1 = examines.Find(s => s.Operation == Operation.EditUserMain && s.IsPassed == null);
                if (examine1 != null)
                {
                    await _userService.UpdateUserData(user, examine1);
                }
            }
            return await _userService.GetUserInforViewModel(user);
        }

        [AllowAnonymous]
        [HttpGet("{id}")]
        [HttpGet]
        public async Task<ActionResult<PersonalSpaceViewModel>> GetUserViewAsync(string id = "")
        {
            ApplicationUser user = null;

            if (id == "")
            {
                //获取当前登入用户
                //获取当前用户ID
                user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
                id = user.Id;
            }

            //获取当前用户ID
            try
            {
                user = await _userRepository.GetAll().AsNoTracking()
                                          .Include(x => x.SignInDays)
                                          .Include(s => s.FileManager)
                                          .Include(x => x.Certification).ThenInclude(s => s.Entry)
                                          .FirstOrDefaultAsync(x => x.Id == id);
            }
            catch
            {
                return NotFound();
            }

            if (user == null)
            {
                //未找到用户
                return NotFound();
            }

            //判断是否为当前登入用户
            var isCurrentUser = false;
            var user_ = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            if (user_ != null && user_.Id == user.Id)
            {
                isCurrentUser = true;
            }

            //拉取审核数据
            var examines = await _examineRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && s.Operation != Operation.SubmitHomeBanner)
                .Select(n => new Examine { IsPassed = n.IsPassed, Operation = n.Operation, Context = n.Context, EntryId = n.EntryId, ArticleId = n.ArticleId, TagId = n.TagId, ApplyTime = n.ApplyTime, Id = n.Id })
                .ToListAsync();
            //如果是当前用户 则加载待审核的用户信息
            if (isCurrentUser == true)
            {
                var examine1 = examines.Find(s => s.Operation == Operation.UserMainPage && s.IsPassed == null);
                if (examine1 != null)
                {
                    await _userService.UpdateUserData(user, examine1);
                }
                examine1 = examines.Find(s => s.Operation == Operation.EditUserMain && s.IsPassed == null);
                if (examine1 != null)
                {
                    await _userService.UpdateUserData(user, examine1);
                }
            }

            var userEditInfor = await _userService.GetUserEditInforBindModel(user);

            var model = new PersonalSpaceViewModel
            {
                MainPageContext = user.MainPageContext,
                Id = user.Id,
                IsCurrentUser = isCurrentUser,
                ContributionValue = user.DisplayContributionValue,
                OnlineTime = ((double)user.OnlineTime / 60 / 60),
                LastOnlineTime = user.LastOnlineTime,
                CanComment = user.CanComment ?? true,
                RegisteTime = user.RegistTime,
                Birthday = user.Birthday,
                // 个人空间与编辑契约仍读取/维护用户收藏夹公开开关
#pragma warning disable CS0618
                IsShowFavorites = user.IsShowFavotites,
#pragma warning restore CS0618
                PassedExamineCount = userEditInfor.PassedExamineCount,
                UnpassedExamineCount = userEditInfor.UnpassedExamineCount,
                PassingExamineCount = userEditInfor.PassingExamineCount,
                UsedFilesSpace = userEditInfor.UsedFilesSpace,
                TotalFilesSpace = userEditInfor.TotalFilesSpace,
                TotalExamine = userEditInfor.EditCount,
                LastEditTime = userEditInfor.LastEditTime,
                SteamId = user.SteamId,
                IsShowGameRecord = user.IsShowGameRecord,
                BasicInfor = await _userService.GetUserInforViewModel(user),
                UserCertification = user.Certification?.Entry != null ? _appHelper.GetEntryInforTipViewModel(user.Certification.Entry) : null

            };

            //提前将MarkDown语法转为Html
            model.MainPageContext = _appHelper.MarkdownToHtml(model.MainPageContext);

            //计算各个部分编辑数目
            model.EditEntryNum = examines.Count(s => (s.Operation == Operation.EstablishMain || s.Operation == Operation.EstablishAddInfor || s.Operation == Operation.EstablishImages || s.Operation == Operation.EstablishRelevances || s.Operation == Operation.EstablishTags || s.Operation == Operation.EstablishMainPage));
            model.CreateArticleNum = _articleRepository.Count(s => s.CreateUserId == user.Id);

            return model;
        }

        [AllowAnonymous]
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<PagedResultDto<ExaminedNormalListModel>> GetUserEditRecordAsync([FromQuery] string userId, [FromQuery, System.ComponentModel.DataAnnotations.EnumDataType(typeof(ExamineSortField))] ExamineSortField sortField, [FromQuery, System.ComponentModel.DataAnnotations.EnumDataType(typeof(SortDirection))] SortDirection sortDirection, [FromQuery] int maxResultCount, [FromQuery] int currentPage, [FromQuery] string screeningConditions)
        {
            var viewer = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            return await _examineService.GetPaginatedResult(new GetExamineInput
            {
                IncludeOwnBanners = viewer != null && viewer.Id == userId,
                ScreeningConditions = screeningConditions,
                Sorts = [new(sortField, sortDirection)],
                CurrentPage = currentPage,
                MaxResultCount = maxResultCount,
                UserId = userId
            }, 0, userId);
        }

        [HttpGet]
        public async Task<ActionResult<List<Message>>> GetUserMessagesAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var messages = await _messageRepository.GetAll().AsNoTracking().Where(s => s.ApplicationUserId == user.Id).AsNoTracking().ToListAsync();

            foreach (var item in messages)
            {
                item.Image = _appHelper.GetImagePath(item.Image, "user.png");
            }

            return messages;
        }

        [HttpGet("{currentPage}/{MaxResultCount}/{IsVisual}")]
        public async Task<ActionResult<PagedResultDto<Message>>> GetUserMessageAsync(int currentPage, int MaxResultCount, bool IsVisual)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var input = new GetMessageInput
            {
                CurrentPage = currentPage,
                MaxResultCount = MaxResultCount,
                ScreeningConditions = "全部",
                IsVisual = IsVisual
            };
            var dtos = await _messageService.GetPaginatedResult(input, user.Id);

            //需要清除环回引用
            foreach (var item in dtos.Data)
            {
                if (item.ApplicationUser != null)
                {
                    item.ApplicationUser = null;
                }
                //获取图片链接
                item.Image = _appHelper.GetImagePath(item.Image, "user.png");
            }
            return dtos;
        }

        [HttpPost]
        public async Task<ActionResult<Result>> SignInAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //转换成东八区
            var dateTime = DateTime.Now.ToCstTime().AddHours(8);
            //计算连续签到天数和今天是否签到
            if (await _signInDayRepository.GetAll().AnyAsync(s => s.ApplicationUserId == user.Id && s.Time.Date == dateTime.Date) == false)
            {
                await _signInDayRepository.InsertAsync(new SignInDay
                {
                    ApplicationUser = user,
                    ApplicationUserId = user.Id,
                    Time = DateTime.Now.ToCstTime()
                });
            }

            //更新用户积分
            await _userService.UpdateUserIntegral(user);
            await _rankService.UpdateUserRanks(user);

            return new Result { Successful = true };

        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<EditFormResponse<EditParts>>> GetEditFormAsync([FromQuery] long? reEditId = null)
        {
            using var scope = new RecordReadScope(_editWork.Db);
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
            if (user == null) return Unauthorized();
            var data = new EditParts
            {
                EditUserMain = (await EditUserDataAsync()).Value,
                UserMainPage = (await EditMainPageAsync()).Value
            };
            var result = new EditFormResponse<EditParts> { Mode = EditMode.Existing, Data = data };
            if (reEditId == null) return result;
            var record = await _editWork.Db.Examines.SingleOrDefaultAsync(e => e.Id == reEditId &&
                e.ApplicationUserId == user.Id && e.IsPassed == false &&
                (e.Operation == Operation.UserMainPage || e.Operation == Operation.EditUserMain) &&
                e.EntryId == null && e.ArticleId == null && e.VideoId == null && e.TagId == null && e.CommentId == null &&
                e.PeripheryId == null && e.PlayedGameId == null && e.DisambigId == null && e.FavoriteFolderId == null);
            if (record == null) return NotFound();
            var restored = result.Recovery = new() { RecordId = record.Id, Note = record.Note,
                Comments = record.Comments, Targets = [record.Operation] };
            if (record.Operation == Operation.UserMainPage)
                restored.Parts.UserMainPage = new() { Id = user.Id, MainPage = record.Context };
            else
            {
                var profile = await _editWork.Db.Users.SingleAsync(u => u.Id == user.Id);
                await _userService.UpdateUserData(profile, record);
                var model = restored.Parts.EditUserMain = new EditUserDataViewModel();
                CopyProfile(model, profile);
            }
            return result;
        }

        private static void CopyProfile(EditUserDataViewModel model, ApplicationUser user)
        {
            model.Id = user.Id;
            model.UserName = user.UserName;
            model.BackgroundName = user.BackgroundImage;
            model.MBgImageName = user.MBgImage;
            model.SBgImageName = user.SBgImage;
            model.PhotoName = user.PhotoPath;
            model.PersonalSignature = user.PersonalSignature;
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<EditUserMainPageViewModel>> EditMainPageAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
            if (user == null) return Unauthorized();

            //判断用户是否有待审核的主页编辑记录
            var examine = await _examineService.GetUserInforActiveExamineAsync(user.Id, Operation.UserMainPage);

            if (examine != null)
            {
                user = await _editWork.Db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
                await _userService.UpdateUserData(user, examine);
            }
            var model = new EditUserMainPageViewModel
            {
                Id = user.Id,
                MainPage = user.MainPageContext
            };

            return model;
        }

        [HttpPost]
        public async Task<ActionResult<Result>> EditMainPageAsync(EditUserMainPageViewModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            if (user == null) return Unauthorized();
            return await _editWork.RunAsync(async () =>
            {
                await _editWork.LockAsync<ApplicationUser>(user.Id);
                var profile = await _editWork.Db.Users.AsTracking().SingleAsync(u => u.Id == user.Id);
                await _editWork.Db.Entry(profile).ReloadAsync();
                return await SaveMainPageAsync(profile, model);
            }, result => result.Successful);
        }

        private async Task<Result> SaveMainPageAsync(ApplicationUser user, EditUserMainPageViewModel model)
        {
            // GET 会合并本人待审核内容，POST 必须使用同一基线，避免重复提交已有草稿。
            var pending = await _examineService.GetUserInforActiveExamineAsync(user.Id, Operation.UserMainPage);
            var currentContent = pending != null ? pending.Context : user.MainPageContext;
            if (MarkdownContentComparer.AreEquivalent(model.MainPage, currentContent))
            {
                return new Result { Successful = true };
            }

            //检查是否超过编辑上限
            if (pending == null && await _examineRepository.CountAsync(s => s.ApplicationUserId == user.Id && s.IsPassed == null) > ToolHelper.MaxEditorCount)
            {
                return new Result { Successful = false, Error = "当前已超过最大待审核编辑数目，请等待审核通过后继续编辑，长时间未更新请联系管理员" };
            }

            //保存并尝试应用审核记录；保留实际提交的 Markdown 原文。
            await _editRecordService.SaveAndApplyEditRecord(user, user, model.MainPage, Operation.UserMainPage, model.Note);


            return new Result { Successful = true };

        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<EditUserDataViewModel>> EditUserDataAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
            if (user == null) return Unauthorized();
            user = await _userRepository.GetAll().AsNoTracking()
                .Include(s => s.ThirdPartyLoginInfors)
                .Include(s => s.Certification).ThenInclude(s => s.Entry)
                .FirstOrDefaultAsync(s => s.Id == user.Id) ?? user;

            //判断用户是否有待审核的主页编辑记录
            var examine = await _examineService.GetUserInforActiveExamineAsync(user.Id, Operation.EditUserMain);
            if (examine != null)
            {
                await _userService.UpdateUserData(user, examine);
            }


            EditUserDataViewModel model = new();
            model.Email = ToolHelper.GetxxxString(user.Email);
            model.Phone = ToolHelper.GetxxxString(user.PhoneNumber);
            CopyProfile(model, user);
            model.Birthday = user.Birthday;
            model.CanComment = user.CanComment ?? true;
            model.SteamIds = user.SteamId?.Split(",")?.Where(s => !string.IsNullOrWhiteSpace(s))?.ToList() ?? [];
            model.Id = user.Id;
            // 个人空间编辑契约仍映射用户收藏夹公开开关
#pragma warning disable CS0618
            model.IsShowFavorites = user.IsShowFavotites;
#pragma warning restore CS0618
            model.IsShowGameRecord = user.IsShowGameRecord;
            model.QQAccountName = user.ThirdPartyLoginInfors?.FirstOrDefault(s => s.Type == ThirdPartyLoginType.QQ)?.Name;
            model.GroupQQ = user.GroupQQ == 0 ? "" : ToolHelper.GetxxxString(user.GroupQQ.ToString());
            model.LastChangePasswordTime = user.LastChangePasswordTime;
            model.Ranks = await _rankService.GetUserRankListForEdit(user);


            //判断用户是否有认证申请
            examine = await _examineService.GetUserInforActiveExamineAsync(user.Id, Operation.RequestUserCertification);
            if (examine != null)
            {
                var userCertification = new UserCertification();
                await _userService.UpdateUserCertificationData(userCertification, examine);

                model.UserCertificationModel = new EditUserCertificationModel
                {
                    IsPending = true,
                    EntryName = userCertification.Entry.DisplayName,
                    Note = examine.Note,
                    Type = userCertification.Entry.Type == EntryType.ProductionGroup ? UserCertificationType.Group : UserCertificationType.Staff,
                };
            }
            else
            {
                model.UserCertificationModel = new EditUserCertificationModel
                {
                    EntryName = user.Certification?.Entry?.DisplayName,
                    Type = (user.Certification?.Entry?.Type ?? EntryType.Staff) == EntryType.ProductionGroup ? UserCertificationType.Group : UserCertificationType.Staff
                };
            }

            return model;
        }

        [HttpPost]
        public async Task<ActionResult<Result>> EditUserDataAsync(EditUserDataViewModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            if (user == null) return Unauthorized();
            var originalSteamId = user.SteamId ?? "";
            if (model.SteamIds == null)
                return new Result { Successful = false, Error = "SteamId列表不能为空；解除绑定请提交空列表" };

            // GET 将旧数据中的空项滤掉。原样提交时保留数据库原值，避免误解绑和触发同步。
            var previous = originalSteamId.Split(',').Where(id => !string.IsNullOrWhiteSpace(id));
            var steamId = previous.SequenceEqual(model.SteamIds) ? originalSteamId : string.Join(",", model.SteamIds);
            // 未修改旧绑定时允许保存其它资料；新增或修改绑定使用与前端相同的校验。
            if (steamId != originalSteamId)
            {
                if (!model.TryNormalizeSteamIds(out var normalized))
                {
                    return new Result { Successful = false, Error = "请输入正确的 SteamID64（纯数字），多个 ID 请用逗号分隔，不要留空项" };
                }
                steamId = string.Join(",", normalized);
            }

            SteamSyncSnapshot snapshot = null;
            if (steamId != originalSteamId && steamId.Length > 0)
            {
                snapshot = await _steamInforService.FetchSteamAsync(steamId, HttpContext?.RequestAborted ?? default);
                if (snapshot == null)
                    return new Result { Error = "无法获取 Steam 信息，请检查 SteamID、库存公开设置或稍后重试。" };
            }

            return await _editWork.RunAsync(async () =>
            {
                await _editWork.LockAsync<ApplicationUser>(user.Id);
                var profile = await _editWork.Db.Users.AsTracking().SingleAsync(u => u.Id == user.Id);
                await _editWork.Db.Entry(profile).ReloadAsync();
                if ((profile.SteamId ?? "") != originalSteamId)
                    return new Result { Code = "STEAM_CHANGED", Error = "Steam 绑定已变化，请刷新资料后再试。" };
                return await SaveProfileAsync(profile, model, steamId, snapshot);
            }, result => result.Successful);
        }

        private async Task<Result> SaveProfileAsync(ApplicationUser user, EditUserDataViewModel model, string steamId, SteamSyncSnapshot snapshot)
        {
            var current = user;
            var pending = await _examineService.GetUserInforActiveExamineAsync(user.Id, Operation.EditUserMain);
            if (pending != null)
            {
                current = await _editWork.Db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
                await _userService.UpdateUserData(current, pending);
            }
            bool Changed(ApplicationUser value) => value.UserName != model.UserName ||
                (value.PersonalSignature ?? "") != (model.PersonalSignature ?? "") ||
                (value.PhotoPath ?? "") != (model.PhotoName ?? "") || (value.BackgroundImage ?? "") != (model.BackgroundName ?? "") ||
                (value.MBgImage ?? "") != (model.MBgImageName ?? "") || (value.SBgImage ?? "") != (model.SBgImageName ?? "");
            var submitProfile = Changed(current);
            if (submitProfile && !Changed(user))
                return new Result { Code = "PENDING_UNCHANGED", Error = "资料与正式版本相同，原待审稿仍有效。" };
            //检查重名
            if (submitProfile && user.UserName != model.UserName)
            {
                if (await _userRepository.GetAll().AnyAsync(s => s.UserName == model.UserName))
                {
                    return new Result { Successful = false, Error = "该用户名已被使用" };
                }
            }

            var ranks = await _rankService.GetUserRankListForEdit(user);
            var ranksChanged = model.Ranks != null && !ranks.OrderBy(r => r.Name).Select(r => (r.Name, r.IsShow))
                .SequenceEqual(model.Ranks.OrderBy(r => r.Name).Select(r => (r.Name, r.IsShow)));
            // 个人空间编辑契约仍维护用户收藏夹公开开关
#pragma warning disable CS0618
            var direct = user.Birthday != model.Birthday || (user.CanComment ?? true) != model.CanComment ||
                user.IsShowGameRecord != model.IsShowGameRecord || user.IsShowFavotites != model.IsShowFavorites ||
                steamId != (user.SteamId ?? "");
#pragma warning restore CS0618
            if (!direct && !submitProfile && !ranksChanged) return new Result { Successful = true, Outcome = "Unchanged" };
            if (user.Birthday != model.Birthday) user.Birthday = model.Birthday;
            if ((user.CanComment ?? true) != model.CanComment) user.CanComment = model.CanComment;

            //判断SteamId是否改变
            if (steamId != (user.SteamId ?? ""))
            {
                user.SteamId = steamId;
                if (snapshot != null)
                {
                    await _steamInforService.ApplySteamAsync(user, snapshot);
                    //尝试添加G币
                    await _userService.TryAddGCoins(user.Id, UserIntegralSourceType.BindSteamId, 10, null);

                    // 如果还有评语 继续添加G币
                    if (await _playedGameRepository.AnyAsync(s => s.ApplicationUserId == user.Id && string.IsNullOrWhiteSpace(s.PlayImpressions) == false && s.LastEditTime.Year == 2024))
                    {
                        await _userService.TryAddGCoins(user.Id, UserIntegralSourceType.AnniversariesShare, 1, null);
                    }
                }
            }
            user.IsShowGameRecord = model.IsShowGameRecord;
            // 个人空间编辑契约仍维护用户收藏夹公开开关
#pragma warning disable CS0618
            user.IsShowFavotites = model.IsShowFavorites;
#pragma warning restore CS0618
            if (ranksChanged) await _rankService.UpdateUserRanksIsHidden(user, model.Ranks);
            if (direct) await _userRepository.UpdateAsync(user);

            if (submitProfile)
            {
                //添加修改记录
                //新建审核数据对象
                var userMain = new UserMain
                {
                    UserName = model.UserName,
                    PersonalSignature = model.PersonalSignature,
                    PhotoPath = model.PhotoName,
                    BackgroundImage = model.BackgroundName,
                    MBgImage = model.MBgImageName,
                    SBgImage = model.SBgImageName
                };

                //保存并尝试应用审核记录
                await _editRecordService.SaveAndApplyEditRecord(user, user, userMain, Operation.EditUserMain, model.Note);
            }

            return new Result { Successful = true };
        }

        [HttpPost]
        public async Task<ActionResult<Result>> ReadedAllMessagesAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            await _messageRepository.GetAll().Where(s => s.ApplicationUserId == user.Id).ExecuteUpdateAsync(s => s.SetProperty(s => s.IsReaded, b => true));

            return new Result { Successful = true };
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> EditMessageIsReadedAsync(EditMessageIsReadedModel model)
        {
            await _messageRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(s => s.IsReaded, b => model.IsReaded));

            return new Result { Successful = true };
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> DeleteMessagesAsync(DeleteMessagesModel model)
        {
            await _messageRepository.GetAll().Where(s => model.Ids.Contains(s.Id)).ExecuteDeleteAsync();

            return new Result { Successful = true };
        }

        [HttpPost]
        public async Task<ActionResult<Result>> UserEditMessageIsReadedAsync(EditMessageIsReadedModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //判断是否为管理员
            var isAdmin = _userService.CheckCurrentUserRole("Admin");
            await _messageRepository.GetAll().Where(s => (isAdmin || s.ApplicationUserId == user.Id) && model.Ids.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(s => s.IsReaded, b => model.IsReaded));

            return new Result { Successful = true };
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<MessageOverviewModel, MessageSortField>> ListMessages(QueryParameterModel<MessageSortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<Message, MessageSortField>(_messageRepository.GetAll().AsSingleQuery().Include(s => s.ApplicationUser), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Text.Contains(model.SearchText) || s.Title.Contains(model.SearchText) || s.LinkTitle.Contains(model.SearchText)), ListMessagesSorting);

            return new QueryResultModel<MessageOverviewModel, MessageSortField>
            {
                Items = await items.Select(s => new MessageOverviewModel
                {
                    Id = s.Id,
                    Type = s.Type,
                    PostTime = s.PostTime,
                    Text = s.Text,
                    Title = s.Title,
                    UserId = s.ApplicationUser.Id,
                    UserName = s.ApplicationUser.UserName,
                    Link = s.Link,
                    IsReaded = s.IsReaded
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }

        [HttpPost]
        public async Task<ActionResult<Result>> UserDeleteMessagesAsync(DeleteMessagesModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //判断是否为管理员
            var isAdmin = _userService.CheckCurrentUserRole("Admin");
            await _messageRepository.GetAll().Where(s => (isAdmin || s.ApplicationUserId == user.Id) && model.Ids.Contains(s.Id)).ExecuteDeleteAsync();

            return new Result { Successful = true };
        }

        [HttpGet]
        public async Task<ActionResult<long>> GetUserUnReadedMessageCountAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            return await _messageRepository.CountAsync(s => s.ApplicationUserId == user.Id && s.IsReaded == false);
        }

        /// <summary>
        /// 获取每日任务
        /// </summary>
        [HttpPost]
        public async Task<ActionResult<UserTaskModel>> GetUserTasks()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            user = await _userRepository.GetAll().Include(s => s.SignInDays).FirstOrDefaultAsync(s => s.Id == user.Id);

            var dateTime = DateTime.Now.ToCstTime();
            var model = new UserTaskModel
            {
                IsSignIn = await _signInDayRepository.GetAll().AnyAsync(s => s.ApplicationUserId == user.Id && s.Time.Date == dateTime.Date),
                IsComment = await _examineRepository.GetAll().AnyAsync(s => s.ApplicationUserId == user.Id && s.IsPassed == true && s.ApplyTime.Date == dateTime.Date && s.Operation == Operation.PubulishComment),
                IsEdit = await _examineRepository.GetAll().AnyAsync(s => s.ApplicationUserId == user.Id && s.IsPassed == true && s.ApplyTime.Date == dateTime.Date && s.Operation != Operation.PubulishComment && s.Operation != Operation.SubmitHomeBanner),
                IsAnniversariesLiveBookings = await _userIntegralRepository.AnyAsync(s => s.ApplicationUserId == user.Id && s.SourceType == UserIntegralSourceType.AnniversariesLiveBookings && s.Type == UserIntegralType.GCoins && s.Time.AddDays(270) > dateTime),
                IsAnniversariesLottery = await _userIntegralRepository.AnyAsync(s => s.ApplicationUserId == user.Id && s.SourceType == UserIntegralSourceType.AnniversariesLotteries && s.Type == UserIntegralType.GCoins && s.Time.AddDays(270) > dateTime),
                IsAnniversariesShare = await _userIntegralRepository.AnyAsync(s => s.ApplicationUserId == user.Id && s.SourceType == UserIntegralSourceType.AnniversariesShare && s.Type == UserIntegralType.GCoins && s.Time.AddDays(270) > dateTime),
            };

            //获取签到信息
            var sign = _userService.GetUserSignInDays(user);
            model.IsSignIn = sign.IsSignIn;
            model.SignInDays = sign.SignInDays;

            //绑定SteamId
            if (await _userIntegralRepository.AnyAsync(s => s.ApplicationUserId == user.Id))
            {
                model.IsBindSteamId = true;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(user.SteamId))
                {
                    model.IsBindSteamId = false;
                }
                else
                {
                    await _userService.TryAddGCoins(user.Id, UserIntegralSourceType.BindSteamId, 10, null);
                    model.IsBindSteamId = true;


                }
            }

            // 分享游玩记录
            if (model.IsAnniversariesShare == false && model.IsBindSteamId)
            {
                // 如果还有评语 继续添加G币
                if (await _playedGameRepository.AnyAsync(s => s.ApplicationUserId == user.Id && string.IsNullOrWhiteSpace(s.PlayImpressions) == false && s.LastEditTime.Year == 2024))
                {
                    await _userService.TryAddGCoins(user.Id, UserIntegralSourceType.AnniversariesShare, 1, null);
                    model.IsAnniversariesShare = true;
                }

            }

            return model;

        }


        /// <summary>
        /// 尝试完成任务
        /// </summary>
        [HttpPost]
        public async Task<ActionResult<Result>> SetUserTaskFinsh(SetUserTaskFinshModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            user = await _userRepository.GetAll().Include(s => s.SignInDays).FirstOrDefaultAsync(s => s.Id == user.Id);

            if (model.Type == UserIntegralSourceType.AnniversariesLiveBookings)
            {
                await _userService.TryAddGCoins(user.Id, UserIntegralSourceType.AnniversariesLiveBookings, 1, null);
            }

            return new Result { Successful = true };

        }


        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<UserEditInforBindModel>> GetUserEditInforBindModelAsync(string id)
        {

            var user = await _userRepository.GetAll().Include(s => s.FileManager).FirstOrDefaultAsync(s => s.Id == id);
            if (user == null)
            {
                return NotFound("无法找到该用户");
            }

            return await _userService.GetUserEditInforBindModel(user);
        }

        /// <summary>
        /// 编辑个人收件地址
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        public async Task<ActionResult<EditUserAddressModel>> EditUserAddress()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            user = await _userRepository.GetAll().AsNoTracking()
                .Include(s => s.UserAddress)
                .FirstOrDefaultAsync(s => s.Id == user.Id);

            if (user.UserAddress == null)
            {
                return new EditUserAddressModel();
            }


            var model = new EditUserAddressModel
            {
                Address = user.UserAddress.Address,
                PhoneNumber = user.UserAddress.PhoneNumber,
                RealName = user.UserAddress.RealName
            };

            return model;
        }

        [HttpPost]
        public async Task<ActionResult<Result>> EditUserAddress(EditUserAddressModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var address = await _userAddressRepository.FirstOrDefaultAsync(s => s.ApplicationUserId == user.Id);

            if (address == null)
            {
                address = new UserAddress
                {
                    Address = model.Address,
                    PhoneNumber = model.PhoneNumber,
                    RealName = model.RealName,
                    ApplicationUserId = user.Id
                };
                await _userAddressRepository.InsertAsync(address);
            }
            else
            {
                address.Address = model.Address;
                address.RealName = model.RealName;
                address.PhoneNumber = model.PhoneNumber;
                await _userAddressRepository.UpdateAsync(address);
            }

            return new Result { Successful = true };
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<Result>> AddUserIntegralAsync(AddUserIntegralModel model)
        {
            if (await _userRepository.GetAll().AnyAsync(s => s.Id == model.UserId) == false)
            {
                return new Result { Successful = false, Error = "未找到该用户" };
            }

            await _userService.AddUserIntegral(model);

            return new Result { Successful = true };
        }

        /// <summary>
        /// 解除绑定群聊QQ号
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> UnBindGroupQQAsync(UnBindGroupQQModel model)
        {
            //提前判断是否通过人机验证
            if (_appHelper.CheckRecaptcha(model.Verification) == false)
            {
                return BadRequest(new Result { Error = "没有通过人机验证" });
            }

            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            if (user == null)
            {
                return new Result { Error = "未找到该用户" };
            }

            user.GroupQQ = 0;
            await _userRepository.UpdateAsync(user);

            return new Result { Successful = true };
        }

        /// <summary>
        /// 生成绑定QQ的身份识别码
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> GetBindGroupQQCodeAsync(BindGroupQQModel model)
        {
            //提前判断是否通过人机验证
            if (_appHelper.CheckRecaptcha(model.Verification) == false)
            {
                return BadRequest(new Result { Error = "没有通过人机验证" });
            }

            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            if (user == null)
            {
                return new Result { Error = "未找到该用户" };
            }


            return new Result { Successful = true, Error = await _userService.GenerateBindGroupQQCode(user) };
        }

        /// <summary>
        /// 获取用户发表的文章
        /// </summary>
        /// <param name="id"></param>
        /// <param name="currentPage"></param>
        /// <param name="maxResultCount"></param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<UserArticleListModel>> GetUserArticles(string id, [FromQuery] int currentPage = 1, [FromQuery] int maxResultCount = 10)
        {
            currentPage = Math.Max(1, currentPage);
            maxResultCount = Math.Max(1, maxResultCount);
            var query = _articleRepository.GetAll().Include(s => s.CreateUser).AsNoTracking()
                .Where(s => s.CreateUserId == id && s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false);

            var totalCount = await query.CountAsync();
            var items = await query.OrderByDescending(s => s.Id)
                .Skip((currentPage - 1) * maxResultCount)
                .Take(maxResultCount)
                .ToListAsync();

            var model = new UserArticleListModel
            {
                CurrentPage = currentPage,
                MaxCount = maxResultCount,
                TotalCount = totalCount
            };
            foreach (var item in items)
            {
                model.Items.Add(_appHelper.GetArticleInforTipViewModel(item));
            }

            return model;
        }

        /// <summary>
        /// 获取用户发表的视频
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<UserVideoListModel>> GetUserVideos(string id)
        {
            var items = await _videoRepository.GetAll().Include(s => s.CreateUser).AsNoTracking().Where(s => s.CreateUserId == id && s.IsHidden == false && string.IsNullOrWhiteSpace(s.Name) == false).ToListAsync();

            var model = new UserVideoListModel();
            foreach (var item in items.OrderByDescending(s => s.Id))
            {
                model.Items.Add(_appHelper.GetVideoInforTipViewModel(item));
            }

            return model;
        }

        /// <summary>
        /// 获取用户待审核的编辑对象列表
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        public async Task<ActionResult<List<UserPendingDataModel>>> GetUserPendingData()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            return await _examineService.GetUserPendingData(user.Id);
        }

        /// <summary>
        /// 编辑用户认证
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> EditUserCertificationAsync(EditUserCertificationModel model)
        {
            //提前判断是否通过人机验证
            //if (_appHelper.CheckRecaptcha(model.Verification) == false)
            //{
            //    return BadRequest(new Result { Error = "没有通过人机验证" });
            //}
            Entry entry = null;

            if (string.IsNullOrWhiteSpace(model.EntryName) == false)
            {
                if ((await _userService.GetAllNotCertificatedEntriesAsync()).Contains(model.EntryName) == false)
                {
                    return new Result { Successful = false, Error = "词条不存在或被占用" };
                }
                entry = await _entryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Name == model.EntryName);

                if (entry == null)
                {
                    return new Result { Successful = false, Error = "词条不存在或被占用" };
                }
            }

            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var userCertification = await _userCertificationRepository.FirstOrDefaultAsync(s => s.ApplicationUserId == user.Id);

            var userCertificationMain = new UserCertificationMain();

            if (userCertification == null)
            {
                if (entry == null)
                {
                    await _examineRepository.DeleteAsync(s => s.ApplicationUserId == user.Id && s.Operation == Operation.RequestUserCertification && s.IsPassed == null);
                    return new Result { Successful = true };
                }
                else
                {
                    userCertification = await _userCertificationRepository.InsertAsync(new UserCertification
                    {
                        ApplicationUserId = user.Id
                    });

                    userCertificationMain.EntryId = entry.Id;


                }

            }
            else
            {
                if (entry == null)
                {
                    userCertification.EntryId = null;
                    userCertification.Entry = null;

                    userCertification = await _userCertificationRepository.UpdateAsync(userCertification);

                    await _examineRepository.DeleteAsync(s => s.ApplicationUserId == user.Id && s.Operation == Operation.RequestUserCertification && s.IsPassed == null);
                    return new Result { Successful = true };
                }
                else
                {
                    userCertificationMain.EntryId = entry.Id;

                }
            }

            //保存并尝试应用审核记录
            await _editRecordService.SaveAndApplyEditRecord(userCertification, user, userCertificationMain, Operation.RequestUserCertification, model.Note, false, false);

            return new Result { Successful = true };
        }

        /// <summary>
        /// 获取输入提示
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<List<string>>> GetAllNotCertificatedEntriesAsync([FromQuery] EntryType type)
        {
            return await _userService.GetAllNotCertificatedEntriesAsync(type);
        }


        /// <summary>
        /// 获取用户热力图
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<EChartsHeatMapOptionModel>> GetUserHeatMap([FromQuery] string id, [FromQuery] UserHeatMapType type, [FromQuery] long afterTime, [FromQuery] long beforeTime)
        {
            var after = afterTime.ToString().TransTime();
            var before = beforeTime.ToString().TransTime();

            return type switch
            {
                UserHeatMapType.EditRecords => await _userService.GetUserEditRecordHeatMap(id, after, before),
                UserHeatMapType.SignInDays => await _userService.GetUserSignInDaysHeatMap(id, after, before),
                _ => BadRequest($"不支持的热力图类型：{type}")
            };
        }



        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<KanbanPermissionsModel>> GetKanbanPermissions()
        {
            return new KanbanPermissionsModel { Permissions = true };
        }
    }
}
