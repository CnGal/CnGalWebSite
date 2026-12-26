using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Ranks;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.Core.Models;
using CnGalWebSite.Core.Services.Query;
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
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.EditRecords;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Home;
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
    [Route("api/examines/[action]")]
    [ApiController]
    public partial class ExaminesAPIController : ControllerBase
    {
        private static readonly SortMap<UserMonitor, UserMonitorSortField> ListUserMonitorsSorting =
            new SortMap<UserMonitor, UserMonitorSortField>(UserMonitorSortField.Id, UserMonitorSortField.Id)
            .Add(UserMonitorSortField.CreateTime, s => s.CreateTime)
            .Add(UserMonitorSortField.EntryId, s => s.Entry.Id)
            .Add(UserMonitorSortField.EntryName, s => s.Entry.Name)
            .Add(UserMonitorSortField.Type, s => s.Entry.Type)
            .Add(UserMonitorSortField.Id, s => s.Id);

        private static readonly SortMap<UserReviewEditRecord, UserReviewEditRecordSortField> ListUserReviewEditRecordsSorting =
            new SortMap<UserReviewEditRecord, UserReviewEditRecordSortField>(UserReviewEditRecordSortField.Id, UserReviewEditRecordSortField.Id)
            .Add(UserReviewEditRecordSortField.ExamineId, s => s.ExamineId.Value)
            .Add(UserReviewEditRecordSortField.State, s => s.State)
            .Add(UserReviewEditRecordSortField.EntryId, s => s.Examine.Entry.Id)
            .Add(UserReviewEditRecordSortField.EntryName, s => s.Examine.Entry.DisplayName)
            .Add(UserReviewEditRecordSortField.Operation, s => s.Examine.Operation)
            .Add(UserReviewEditRecordSortField.UserId, s => s.Examine.ApplicationUserId)
            .Add(UserReviewEditRecordSortField.UserName, s => s.Examine.ApplicationUser.UserName)
            .Add(UserReviewEditRecordSortField.ReviewedTime, s => s.ReviewedTime)
            .Add(UserReviewEditRecordSortField.Id, s => s.Id);

        private static readonly SortMap<Examine, ExamineSortField> ListExaminesSorting =
            new SortMap<Examine, ExamineSortField>(ExamineSortField.Id, ExamineSortField.Id)
            .Add(ExamineSortField.Id, s => s.Id)
            .Add(ExamineSortField.Operation, s => s.Operation)
            .Add(ExamineSortField.IsPassed, s => s.IsPassed)
            .Add(ExamineSortField.PassedTime, s => s.PassedTime)
            .Add(ExamineSortField.ApplyTime, s => s.ApplyTime)
            .Add(ExamineSortField.Comments, s => s.Comments)
            .Add(ExamineSortField.ApplicationUserId, s => s.ApplicationUserId)
            .Add(ExamineSortField.UserName, s => s.ApplicationUser.UserName)
            .Add(ExamineSortField.PassedAdminName, s => s.PassedAdminName);


        
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<Tag, int> _tagRepository;
        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Disambig, int> _disambigRepository;
        private readonly IRepository<Message, long> _messageRepository;
        private readonly IRepository<Comment, long> _commentRepository;
        private readonly IRepository<Periphery, long> _peripheryRepository;
        private readonly IRepository<PlayedGame, long> _playedGameRepository;
        private readonly IRepository<ApplicationUser, string> _userRepository;
        private readonly IRepository<UserMonitor, long> _userMonitorsRepository;
        private readonly IRepository<UserReviewEditRecord, long> _userReviewEditRecordRepository;
        private readonly IRepository<UserCertification, long> _userCertificationRepository;
        private readonly IRepository<Video, long> _videoRepository;
        private readonly IRepository<FavoriteFolder, long> _favoriteFolderRepository;
        private readonly IAppHelper _appHelper;
        private readonly IExamineService _examineService;
        private readonly IRankService _rankService;
        private readonly IEditRecordService _editRecordService;
        private readonly IUserService _userService;
        private readonly IQueryService _queryService;
        private readonly EditRecordUnitOfWork _unitOfWork;
        private readonly RecordHistoryService _recordHistory;

        public ExaminesAPIController(IRepository<Disambig, int> disambigRepository, IRankService rankService, IRepository<Comment, long> commentRepository, IUserService userService, IRepository<Video, long> videoRepository,
        IRepository<Message, long> messageRepository, IRepository<ApplicationUser, string> userRepository, IRepository<UserReviewEditRecord, long> userReviewEditRecordRepository, IRepository<FavoriteFolder, long> favoriteFolderRepository,
         IExamineService examineService, IRepository<UserMonitor, long> userMonitorsRepository, IEditRecordService editRecordService, IRepository<UserCertification, long> userCertificationRepository, IQueryService queryService,
        IRepository<Article, long> articleRepository, IAppHelper appHelper, IRepository<Entry, int> entryRepository, IRepository<Periphery, long> peripheryRepository, IRepository<Examine, long> examineRepository, IRepository<Tag, int> tagRepository, IRepository<PlayedGame, long> playedGameRepository, EditRecordUnitOfWork unitOfWork, RecordHistoryService recordHistory)
        {
            
            _entryRepository = entryRepository;
            _examineRepository = examineRepository;
            _tagRepository = tagRepository;
            _appHelper = appHelper;
            _articleRepository = articleRepository;
            _examineService = examineService;
            _messageRepository = messageRepository;
            _commentRepository = commentRepository;
            _disambigRepository = disambigRepository;
            _rankService = rankService;
            _peripheryRepository = peripheryRepository;
            _playedGameRepository = playedGameRepository;
            _userRepository = userRepository;
            _userMonitorsRepository = userMonitorsRepository;
            _userReviewEditRecordRepository = userReviewEditRecordRepository;
            _editRecordService = editRecordService;
            _userCertificationRepository = userCertificationRepository;
            _userService = userService;
            _videoRepository = videoRepository;
            _favoriteFolderRepository = favoriteFolderRepository;
            _queryService = queryService;
            _unitOfWork = unitOfWork;
            _recordHistory = recordHistory;
        }



        /// <summary>
        /// 获取编辑记录详细信息视图
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet("{id}")]
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<ExamineViewModel>> GetExamineViewAsync(long id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            //获取审核单
            Examine examine =
                examine = await _examineRepository.GetAll()
                        .Include(s => s.ApplicationUser)
                        .FirstOrDefaultAsync(x => x.Id == id);


            if (examine == null)
            {
                return NotFound();
            }
            var banner = examine.Operation == Operation.SubmitHomeBanner;
            if (banner && user?.Id != examine.ApplicationUserId && !_userService.CheckCurrentUserRole("Admin"))
                return NotFound();
            //对应赋值
            var model = new ExamineViewModel
            {
                Id = examine.Id,
                UserId = examine.ApplicationUserId,
                ApplyTime = examine.ApplyTime,
                Operation = examine.Operation,
                UserName = examine.ApplicationUser.UserName,
                Comments = examine.Comments,
                PassedAdminName = examine.PassedAdminName,
                Note = examine.Note,
                PassedTime = examine.PassedTime,
                IsPassed = examine.IsPassed,
            };
            //判断是否有前置审核
            if (examine.PrepositionExamineId != null)
            {
                var temp = await _examineRepository.FirstOrDefaultAsync(s => s.Id == examine.PrepositionExamineId && s.IsPassed == null);
                if (temp == null)
                {
                    model.PrepositionExamineId = -1;
                }
                else
                {
                    model.PrepositionExamineId = (int)examine.PrepositionExamineId;
                }
            }


            model.IsAdmin = banner ? _userService.CheckCurrentUserRole("Admin")
                : await _editRecordService.CheckUserExaminePermission(examine, user);
            if (banner)
                return await GetBannerDetailAsync(model, examine);

            if (examine.Operation == Operation.EditPlayedGameMain && !model.IsAdmin && user?.Id != examine.ApplicationUserId)
            {
                var visible = examine.ApplicationUser?.IsShowGameRecord == true
                    && await _playedGameRepository.GetAll().AsNoTracking()
                        .AnyAsync(g => g.Id == examine.PlayedGameId && g.ApplicationUserId == examine.ApplicationUserId
                            && g.ShowPublicly && !g.IsHidden && g.Entry != null && !g.Entry.IsHidden);
                if (!visible)
                {
                    return NotFound();
                }
            }

            if (await _examineService.GetExamineView(model, examine) == false)
            {
                return NotFound();
            }

            //获取敏感词列表
            //if (string.IsNullOrWhiteSpace(examine.Context) == false && user != null && _userService.CheckCurrentUserRole( "Admin"))
            //{
            //    model.SensitiveWords = await _appHelper.GetSensitiveWordsInText(examine.Context);
            //}
            return model;
        }

        /// <summary>
        /// 对编辑进行审核
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [Authorize(Roles = "Admin,Editor")]
        [HttpPost]
        public async Task<ActionResult<ExamineProcResultModel>> ProcAsync(Models.ExaminedViewModel model)
        {
            // 在事务外只解析不可变的目标外键，事务的首次读与编辑提交锁定同一行。
            var target = await SectionQuery.Headers(_examineRepository.GetAll().AsNoTracking()
                .Where(e => e.Id == model.Id)).SingleOrDefaultAsync();
            if (target == null) return NotFound();
            if (target.Operation == Operation.SubmitHomeBanner)
                return await ReviewBannerAsync(model);
            var result = await _unitOfWork.RunAsync(async () =>
            {
                await _unitOfWork.LockTargetAsync(target);
                return await ProcCoreAsync(model);
            }, result => result.Value?.Successful == true, retryOnDeadlock: true);
            if (result.Value?.Successful == true && model.IsPassed)
            {
                await _unitOfWork.AfterCommitAsync(async () =>
                {
                    var record = await _examineRepository.GetAll().AsNoTracking().FirstAsync(e => e.Id == model.Id);
                    var author = await _userRepository.FirstOrDefaultAsync(u => u.Id == record.ApplicationUserId);
                    await _userService.UpdateUserIntegral(author);
                    await _rankService.UpdateUserRanks(author);
                });
            }
            return result;
        }

        private async Task<ActionResult<ExamineProcResultModel>> ProcCoreAsync(Models.ExaminedViewModel model)
        {
            var examine = await _examineRepository.GetAll().Include(s => s.ApplicationUser).FirstOrDefaultAsync(x => x.Id == model.Id);
            if (examine == null)
            {
                return NotFound();
            }

            //判断是否已审核
            if (examine.IsPassed != null)
            {
                return new ExamineProcResultModel { Successful = false, Error = "该记录已经被被审核，不能修改审核状态" };
            }

            //判断是否有前置审核
            if (examine.PrepositionExamineId != null)
            {
                var temp = await _examineRepository.FirstOrDefaultAsync(s => s.Id == examine.PrepositionExamineId && s.IsPassed == null);
                if (temp != null)
                {
                    return new ExamineProcResultModel { Successful = false, Error = $"该审核有一个前置审核,请先对前置审核进行审核，ID{examine.PrepositionExamineId}" };
                }
            }

            //获取当前用户
            var currentUser = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            //获取目标对象
            object entry = null;

            //根据操作类别进行操作
            switch (examine.Operation)
            {
                case Operation.UserMainPage:
                    entry = await _userRepository.GetAll().FirstOrDefaultAsync(s => s.Id == examine.ApplicationUserId);
                    break;
                case Operation.EditUserMain:
                    entry = await _userRepository.GetAll().FirstOrDefaultAsync(s => s.Id == examine.ApplicationUserId);
                    break;
                case Operation.EstablishMain:
                    entry = await _entryRepository.FirstOrDefaultAsync(s => s.Id == examine.EntryId);

                    break;
                case Operation.EstablishAddInfor:
                    entry = await _entryRepository.GetAll()
                        .Include(s=>s.Booking).ThenInclude(s => s.Goals)
                        // 审核回放需要加载历史 Additional 子集合
#pragma warning disable CS0618
                        .Include(s => s.Information).ThenInclude(s => s.Additional)
#pragma warning restore CS0618
                        .Include(s => s.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                        .Include(s=>s.Releases)
                        .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EstablishImages:
                    entry = await _entryRepository.GetAll()
                       .Include(s => s.Pictures)
                       .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EstablishAudio:
                    entry = await _entryRepository.GetAll()
                       .Include(s => s.Audio)
                       .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EstablishWebsite:
                    entry = await _entryRepository.GetAll()
                        .Include(s => s.WebsiteAddInfor).ThenInclude(s => s.Images)
                       .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EstablishRelevances:
                    entry = await _entryRepository.GetAll()
                        .Include(s => s.EntryRelationFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                        .Include(s => s.Outlinks)
                        .Include(s => s.Articles)
                        .Include(s => s.Videos)
                        .FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EstablishTags:
                    entry = await _entryRepository.GetAll().Include(s => s.Tags).FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EstablishMainPage:
                    entry = await _entryRepository.FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                    break;
                case Operation.EditArticleMain:
                    entry = await _articleRepository.FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
                    break;
                case Operation.EditArticleRelevanes:
                    entry = await _articleRepository.GetAll()
                        .Include(s => s.ArticleRelationFromArticleNavigation).ThenInclude(s => s.ToArticleNavigation)
                        .Include(s => s.Entries)
                        .Include(s => s.Videos)
                        .FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
                    break;
                case Operation.EditArticleMainPage:
                    entry = await _articleRepository.FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
                    break;
                case Operation.EditTagMain:
                    entry = await _tagRepository.GetAll().Include(s => s.ParentCodeNavigation).FirstOrDefaultAsync(s => s.Id == examine.TagId);
                    break;
                case Operation.EditTagChildTags:
                    entry = await _tagRepository.GetAll().Include(s => s.InverseParentCodeNavigation).FirstOrDefaultAsync(s => s.Id == examine.TagId);

                    break;
                case Operation.EditTagChildEntries:
                    entry = await _tagRepository.GetAll().Include(s => s.Entries).FirstOrDefaultAsync(s => s.Id == examine.TagId);
                    break;
                case Operation.PubulishComment:
                    entry = await _commentRepository.GetAll()
                            .Include(s => s.ParentCodeNavigation)
                            .FirstOrDefaultAsync(s => s.Id == examine.CommentId);
                    break;
                case Operation.DisambigMain:
                    entry = await _disambigRepository.FirstOrDefaultAsync(s => s.Id == examine.DisambigId);
                    break;
                case Operation.DisambigRelevances:
                    entry = await _disambigRepository.FirstOrDefaultAsync(s => s.Id == examine.DisambigId);
                    break;
                case Operation.EditPeripheryMain:
                    entry = await _peripheryRepository.FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
                    break;
                case Operation.EditPeripheryImages:
                    entry = await _peripheryRepository.GetAll().Include(s => s.Pictures).FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
                    break;
                case Operation.EditPeripheryRelatedEntries:
                    entry = await _peripheryRepository.GetAll()
                            .Include(s => s.RelatedEntries)
                            .FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
                    break;
                case Operation.EditPeripheryRelatedPeripheries:
                    entry = await _peripheryRepository.GetAll()
                            .Include(s => s.PeripheryRelationFromPeripheryNavigation).ThenInclude(s => s.ToPeripheryNavigation)
                            .Include(s => s.PeripheryRelationToPeripheryNavigation)
                            .FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
                    break;
                case Operation.EditPlayedGameMain:
                    entry = await _playedGameRepository.GetAll()
                            .FirstOrDefaultAsync(s => s.Id == examine.PlayedGameId);
                    break;
                case Operation.EditFavoriteFolderMain:
                    entry = await _favoriteFolderRepository.GetAll()
                            .FirstOrDefaultAsync(s => s.Id == examine.FavoriteFolderId);
                    break;
                case Operation.RequestUserCertification:
                    entry = await _userCertificationRepository.GetAll()
                        .Include(s => s.Entry)
                        .Include(s => s.ApplicationUser)
                        .FirstOrDefaultAsync(s => s.ApplicationUserId == examine.ApplicationUserId);
                    break;
                case Operation.EditVideoMain:

                    entry = await _videoRepository.FirstOrDefaultAsync(s => s.Id == examine.VideoId);

                    break;
                case Operation.EditVideoRelevanes:
                    entry = await _videoRepository.GetAll()
                            .Include(s => s.VideoRelationFromVideoNavigation).ThenInclude(s => s.ToVideoNavigation)
                            .Include(s=>s.Entries)
                            .Include(s=>s.Articles)
                            .FirstOrDefaultAsync(s => s.Id == examine.VideoId);
                    break;
                case Operation.EditVideoMainPage:
                    entry = await _videoRepository.FirstOrDefaultAsync(s => s.Id == examine.VideoId);
                    break;
                case Operation.EditVideoImages:
                    entry = await _videoRepository.GetAll()
                       .Include(s => s.Pictures)
                       .FirstOrDefaultAsync(s => s.Id == examine.VideoId);
                    break;
                default:
                    return new ExamineProcResultModel { Successful = false, Error = "未知的操作" };
            }

            if (entry == null)
            {
                return new ExamineProcResultModel { Successful = false, Error = "获取目标对象失败" };
            }

            //判断是否有权限审核目标对象
            if (await _editRecordService.CheckUserExaminePermission(entry, currentUser, examine.Operation == Operation.RequestUserCertification ? false : true) == false)
            {
                return new ExamineProcResultModel { Successful = false, Error = "权限不足" };
            }




            if (!await _unitOfWork.TryClaimAsync(examine, model.IsPassed))
                return new ExamineProcResultModel { Successful = false, Error = "该记录已经被审核，不能修改审核状态" };

            //判断是否通过
            if (model.IsPassed == true)
            {
                //序列化审核数据
                object examineData = null;

                if (examine.Operation == Operation.UserMainPage || examine.Operation == Operation.EditArticleMainPage || examine.Operation == Operation.EstablishMainPage || examine.Operation == Operation.EditVideoMainPage)
                {
                    examineData = examine.Context;
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(examine.Context))
                    {
                        return new ExamineProcResultModel { Successful = false, Error = "审核内容为空" };
                    }
                    using TextReader str = new StringReader(examine.Context);
                    var serializer = new JsonSerializer();
                    examineData = serializer.Deserialize(str, examine.Operation switch
                    {
                        Operation.EditUserMain => typeof(UserMain),
                        Operation.EstablishMain => typeof(ExamineMain),
                        Operation.EstablishAddInfor => typeof(EntryAddInfor),
                        Operation.EstablishImages => typeof(EntryImages),
                        Operation.EstablishAudio => typeof(EntryAudioExamineModel),
                        Operation.EstablishRelevances => typeof(EntryRelevances),
                        Operation.EstablishTags => typeof(EntryTags),
                        Operation.EstablishWebsite => typeof(EntryWebsiteExamineModel),
                        Operation.EditArticleMain => typeof(ExamineMain),
                        Operation.EditArticleRelevanes => typeof(ArticleRelevances),
                        Operation.EditTagMain => typeof(ExamineMain),
                        Operation.EditTagChildTags => typeof(TagChildTags),
                        Operation.EditTagChildEntries => typeof(TagChildEntries),
                        Operation.PubulishComment => typeof(CommentText),
                        Operation.DisambigMain => typeof(DisambigMain),
                        Operation.DisambigRelevances => typeof(DisambigRelevances),
                        Operation.EditPeripheryMain => typeof(ExamineMain),
                        Operation.EditPeripheryImages => typeof(PeripheryImages),
                        Operation.EditPeripheryRelatedEntries => typeof(PeripheryRelatedEntries),
                        Operation.EditPeripheryRelatedPeripheries => typeof(PeripheryRelatedPeripheries),
                        Operation.EditPlayedGameMain => typeof(PlayedGameMain),
                        Operation.EditFavoriteFolderMain => typeof(FavoriteFolderMain),
                        Operation.RequestUserCertification => typeof(UserCertificationMain),
                        Operation.EditVideoMain => typeof(ExamineMain),
                        Operation.EditVideoRelevanes => typeof(VideoRelevances),
                        Operation.EditVideoImages => typeof(VideoImages),
                        _ => throw new NotImplementedException("未知的操作")
                    });
                    if (examineData == null)
                    {
                        return new ExamineProcResultModel { Successful = false, Error = "获取审核数据失败" };
                    }
                }

              
                //应用审核记录
                try
                {
                    await _examineService.ApplyEditRecordToObject(entry, examineData, examine.Operation);
                }
                // 死锁必须冒泡到事务层重试，不能被转换成业务失败结果。
                catch (Exception ex) when (ex is not ConfigurationException && !EditRecordUnitOfWork.IsDeadlock(ex))
                {
                    return new ExamineProcResultModel { Successful = false, Error = "应用审核记录失败，错误信息：" + ex.Message };
                }
               


                //修改审核状态
                examine.Comments = model.Comments;
                examine.PassedAdminName = currentUser.UserName;
                examine.PassedTime = DateTime.Now.ToCstTime();
                examine.IsPassed = true;

                if ( _userService.CheckCurrentUserRole("Admin"))
                {
                    examine.ContributionValue = model.ContributionValue;
                }

         

                examine = await _examineRepository.UpdateAsync(examine);

                //尝试添加审阅
                await _editRecordService.AddEditRecordToUserReview(examine);
            }
            else
            {
                //修改审核状态
                examine.Comments = model.Comments;
                examine.PassedAdminName = currentUser.UserName;
                examine.PassedTime = DateTime.Now.ToCstTime();
                examine.IsPassed = false;
                examine = await _examineRepository.UpdateAsync(examine);
                //修改以其为前置审核的审核状态
                if (await _examineRepository.GetAll().AnyAsync(s => s.IsPassed == null && s.PrepositionExamineId == examine.Id))
                {
                    var temp = _examineRepository.GetAll().Where(s => s.IsPassed == null && s.PrepositionExamineId == examine.Id);
                    foreach (var item in temp)
                    {
                        item.IsPassed = false;
                        item.Comments = "其前置审核被驳回";
                        item.PassedTime = DateTime.Now.ToCstTime();
                        item.PassedAdminName = currentUser.UserName;
                        await _examineRepository.UpdateAsync(item);
                    }
                }
            }

            //给用户发送通知
            //TODO:应该修改为ObjectId和ObjectType实现手动关联 目前的方式占用了无效列
            if (examine.IsPassed == false)
            {
                await _messageRepository.InsertAsync(new Message
                {
                    Title = "编辑驳回提醒",
                    PostTime = DateTime.Now.ToCstTime(),
                    Image = "default/logo.png",
                    Rank = "系统",
                    Text = "你的『" + examine.Operation.GetDisplayName() + "』操作被『" + currentUser.UserName + "』驳回" + (string.IsNullOrWhiteSpace(examine.Comments) ? "" : "，批注『" + examine.Comments + "』"),
                    Link = "home/examines?id=" + examine.Id,
                    LinkTitle = "第" + examine.Id + "条审核记录",
                    Type = (examine.IsPassed ?? false) ? MessageType.ExaminePassed : MessageType.ExamineUnPassed,
                    ApplicationUserId = examine.ApplicationUser.Id
                });

            }

            return new ExamineProcResultModel
            {
                Successful = true,
                Operation = examine.Operation,
                EntryId = examine.EntryId,
                ArticleId = examine.ArticleId,
                TagId = examine.TagId,
                VideoId = examine.VideoId,
                PeripheryId = examine.PeripheryId,
                CommentId = examine.CommentId,
                DisambigId = examine.DisambigId,
                PlayedGameId = examine.PlayedGameId,
                FavoriteFolderId = examine.FavoriteFolderId,
                ApplicationUserId = examine.ApplicationUserId,
            };
        }

        /// <summary>
        /// 获取编辑记录概览
        /// </summary>
        /// <param name="id">要对比的编辑记录</param>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<ExaminesOverviewViewModel>> GetExaminesOverview(long id)
        {
            var examine = await _examineRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.IsPassed == true && s.Operation != Operation.SubmitHomeBanner);
            if (examine == null)
            {
                return NotFound("无法找到该审核");
            }

            var model = new ExaminesOverviewViewModel();
            var examines = new List<Examine>();
            if (examine.EntryId != null)
            {
                var entry = await _entryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examine.EntryId);
                if (entry == null)
                {
                    return NotFound("无法找到审核记录对应的词条");
                }

                model.ObjectId = entry.Id;
                model.ObjectName = entry.DisplayName;
                model.ObjectBriefIntroduction = entry.BriefIntroduction;
                model.Image = (entry.Type == EntryType.Game || entry.Type == EntryType.ProductionGroup) ? _appHelper.GetImagePath(entry.MainPicture, "app.png") : _appHelper.GetImagePath(entry.Thumbnail, "user.png");
                model.IsThumbnail = (entry.Type == EntryType.Game || entry.Type == EntryType.ProductionGroup) ? false : true;
                model.Type = ExaminedNormalListModelType.Entry;

                examines = await _examineRepository.GetAll().AsNoTracking()
                   .Include(s => s.ApplicationUser)
                   .Include(s => s.Entry)
                   .Where(s => s.EntryId == entry.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
            }
            else if (examine.ArticleId != null)
            {
                var article = await _articleRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examine.ArticleId);
                if (article == null)
                {
                    return NotFound("无法找到审核记录对应的文章");
                }

                model.ObjectId = article.Id;
                model.ObjectName = article.DisplayName;
                model.ObjectBriefIntroduction = article.BriefIntroduction;
                model.Image = _appHelper.GetImagePath(article.MainPicture, "app.png");
                model.IsThumbnail = false;
                model.Type = ExaminedNormalListModelType.Article;

                examines = await _examineRepository.GetAll().AsNoTracking()
                    .Include(s => s.ApplicationUser)
                    .Include(s => s.Article)
                    .Where(s => s.ArticleId == article.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
            }
            else if (examine.PeripheryId != null)
            {

                var periphery = await _peripheryRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examine.PeripheryId);
                if (periphery == null)
                {
                    return NotFound("无法找到审核记录对应的周边");
                }

                model.ObjectId = periphery.Id;
                model.ObjectName = periphery.DisplayName;
                model.ObjectBriefIntroduction = periphery.BriefIntroduction;
                model.Image = _appHelper.GetImagePath(periphery.MainPicture, "app.png");
                model.IsThumbnail = false;
                model.Type = ExaminedNormalListModelType.Periphery;

                examines = await _examineRepository.GetAll().AsNoTracking()
                   .Include(s => s.ApplicationUser)
                   .Include(s => s.Periphery)
                   .Where(s => s.PeripheryId == periphery.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
            }
            else if (examine.TagId != null)
            {

                var tag = await _tagRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examine.TagId);
                if (tag == null)
                {
                    return NotFound("无法找到审核记录对应的标签");
                }

                model.ObjectId = tag.Id;
                model.ObjectName = tag.Name;
                model.ObjectBriefIntroduction = tag.BriefIntroduction;
                model.Image = _appHelper.GetImagePath(tag.MainPicture, "app.png");
                model.IsThumbnail = false;
                model.Type = ExaminedNormalListModelType.Tag;

                examines = await _examineRepository.GetAll().AsNoTracking()
                    .Include(s => s.ApplicationUser)
                    .Include(s => s.Tag)
                    .Where(s => s.TagId == tag.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
            }
            else if (examine.VideoId != null)
            {
                var video = await _videoRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.Id == examine.VideoId);
                if (video == null)
                {
                    return NotFound("无法找到审核记录对应的视频");
                }

                model.ObjectId = video.Id;
                model.ObjectName = video.DisplayName;
                model.ObjectBriefIntroduction = video.BriefIntroduction;
                model.Image = _appHelper.GetImagePath(video.MainPicture, "app.png");
                model.IsThumbnail = false;
                model.Type = ExaminedNormalListModelType.Video;

                examines = await _examineRepository.GetAll().AsNoTracking()
                    .Include(s => s.ApplicationUser)
                    .Include(s => s.Video)
                    .Where(s => s.VideoId == video.Id && s.IsPassed == true).OrderBy(s => s.Id).ToListAsync();
            }
            else
            {
                return BadRequest("无效的类型");
            }



            await _recordHistory.PrepareFramesAsync(examines);
            foreach (var item in examines)
            {
                var examinedView = new ExamineViewModel();
                if (await _examineService.GetExamineView(examinedView, item))
                {
                    model.Examines.Add(new EditRecordAloneViewModel
                    {
                        ApplyTime = item.ApplyTime,
                        Comments = item.Comments,
                        EditOverview = examinedView.EditOverview,
                        Id = item.Id,
                        Note = item.Note,
                        Operation = item.Operation,
                        PassedAdminName = item.PassedAdminName,
                        PassedTime = item.PassedTime.Value,
                        UserId = item.ApplicationUserId,
                        IsSelected = item.Id == id,
                        UserName = item.ApplicationUser.UserName
                    });
                }

            }

            return model;
        }

        /// <summary>
        /// 编辑用户监视词条列表
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost]
        public async Task<ActionResult<Result>> EditUserMonitors(EditUserMonitorsModel model)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            if (user == null)
            {
                return NotFound();
            }

            if (model.InMonitor)
            {
                //查找已监视的项目
                var existIds = await _userMonitorsRepository.GetAll().Where(s => s.EntryId != null && model.Ids.Contains(s.EntryId.Value)).Select(s => s.Id).ToListAsync();

                foreach (var item in model.Ids.Where(s => existIds.Contains(s) == false))
                {
                    await _userMonitorsRepository.InsertAsync(new UserMonitor
                    {
                        ApplicationUserId = user.Id,
                        CreateTime = DateTime.Now.ToCstTime(),
                        EntryId = item
                    });
                }
            }
            else
            {
                await _userMonitorsRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && (s.EntryId == null || model.Ids.Contains(s.EntryId.Value))).ExecuteDeleteAsync();
            }

            return new Result { Successful = true };
           
        }

        /// <summary>
        /// 编辑用户审阅编辑记录列表
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost]
        public async Task<ActionResult<Result>> EditUserReviewEditRecordState(EditUserReviewEditRecordStateModel model)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            if (user == null)
            {
                return NotFound();
            }

            //查找已监视的项目
            var existIds = await _userReviewEditRecordRepository.GetAll().AsNoTracking()
                .Include(s=>s.Examine)
                .Where(s => s.ApplicationUserId == user.Id && s.ExamineId != null && model.ExamineIds.Contains(s.ExamineId.Value))
                .Select(s => s.ExamineId)
                .ToListAsync();

            //添加新项目 试着用全部添加的方式
            //foreach (var item in model.ExamineIds.Where(s => existIds.Contains(s) == false))
            //{
            //    await _userReviewEditRecordRepository.InsertAsync(new UserReviewEditRecord
            //    {
            //        ApplicationUserId = user.Id,
            //        ReviewedTime = DateTime.Now.ToCstTime(),
            //        ExamineId = item,
            //        State = model.State,
            //    });
            //}

            //修改旧项目
            _ = await _userReviewEditRecordRepository.GetAll()
                .Where(s => s.ApplicationUserId == user.Id && s.ExamineId != null && model.ExamineIds.Contains(s.ExamineId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(s => s.State, b => model.State));

            var now = DateTime.Now.ToCstTime();
            await _userReviewEditRecordRepository.GetAll()
               .Where(s => s.ApplicationUserId == user.Id && s.ExamineId != null && model.ExamineIds.Contains(s.ExamineId.Value))
               .ExecuteUpdateAsync(s => s.SetProperty(s => s.ReviewedTime, b => now));

            return new Result { Successful = true };

        }

        /// <summary>
        /// 获取用户未读的监视词条编辑记录
        /// </summary>
        /// <returns></returns>
        [Authorize]
        [HttpGet]
        public async Task<ActionResult<UserContentCenterViewModel>> GetUserContentCenterView()
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            if (user == null)
            {
                return NotFound();
            }

            var model = new UserContentCenterViewModel();

            //获取用户编辑信息
            model.UserEditInfor = await _userService.GetUserEditInforBindModel(user);

            //获取未读的审核记录
            var unreadExamineIds =await _userReviewEditRecordRepository.GetAll().AsNoTracking().Include(s=>s.Examine).Where(s => s.ApplicationUserId == user.Id && s.State == EditRecordReviewState.UnRead && s.ExamineId != null).Select(s=>s.ExamineId).ToListAsync();

            var unreadExamines = _examineRepository.GetAll().AsNoTracking().Where(s => unreadExamineIds.Contains(s.Id));

            model.UnReviewExamines = await _examineService.GetExaminesToNormalListAsync(unreadExamines, true);

            //获取未读词条
            var entries = await _entryRepository.GetAll().AsNoTracking()
                .Where(s => unreadExamines.GroupBy(s => s.EntryId.Value).Select(s => s.First().EntryId.Value).Contains(s.Id))
                .ToListAsync();

            foreach(var item in entries)
            {
                model.UnReviewEntries.Add(_appHelper.GetEntryInforTipViewModel(item));
            }

            //获取待审核记录
            var allExamines = _examineRepository.GetAll().Include(s => s.ApplicationUser).AsNoTracking();
            //若不是管理员 则检查认证词条
            if (_userService.CheckCurrentUserRole( "Admin") == false)
            {
                var certifiedEntryId = await GetCertifiedEntryIdAsync(user.Id, HttpContext.RequestAborted);
                if (certifiedEntryId == null)
                {
                    allExamines = allExamines.Where(s => false);
                }
                else
                {
                    allExamines = allExamines.Where(s => s.EntryId == certifiedEntryId);
                }
            }
           
           
                model.PendingExamines = await _examineService.GetExaminesToNormalListAsync(allExamines.Where(s => s.IsPassed == null),true);
            


            return model;
        }

        /// <summary>
        /// 获取用户所有监视列表
        /// </summary>
        /// <returns></returns>
        [Authorize]
        [HttpPost]
        public async Task<QueryResultModel<UserMonitorOverviewModel, UserMonitorSortField>> ListUserMonitors(QueryParameterModel<UserMonitorSortField> model)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            var (items, total) = await _queryService.QueryAsync<UserMonitor, UserMonitorSortField>(_userMonitorsRepository.GetAll().Include(s=>s.Entry).AsSingleQuery().Where(s=>s.Entry!=null).Where(s=>s.ApplicationUserId== user.Id), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Entry.Name.Contains(model.SearchText)), ListUserMonitorsSorting);

            return new QueryResultModel<UserMonitorOverviewModel, UserMonitorSortField>
            {
                Items = await items.Select(s => new UserMonitorOverviewModel
                {
                    CreateTime = s.CreateTime,
                    EntryId=s.Entry.Id,
                    EntryName=s.Entry.Name,
                    Type=s.Entry.Type,
                    Id = s.Id,
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }

        /// <summary>
        /// 获取所有审阅列表
        /// </summary>
        /// <returns></returns>
        [Authorize]
        [HttpPost]
        public async Task<QueryResultModel<UserReviewEditRecordOverviewModel, UserReviewEditRecordSortField>> ListUserReviewEditRecords(QueryParameterModel<UserReviewEditRecordSortField> model)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            var (items, total) = await _queryService.QueryAsync<UserReviewEditRecord, UserReviewEditRecordSortField>(_userReviewEditRecordRepository.GetAll().AsSingleQuery()
                .Include(s => s.Examine).ThenInclude(s => s.Entry)
                .Include(s => s.Examine).ThenInclude(s => s.ApplicationUser)
                .Where(s => s.ExamineId != null &&s.Examine!=null&&s.Examine.Entry!=null && s.ApplicationUserId == user.Id), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.Examine.Entry.Name.Contains(model.SearchText)|| s.Examine.ApplicationUser.UserName.Contains(model.SearchText)), ListUserReviewEditRecordsSorting);

            return new QueryResultModel<UserReviewEditRecordOverviewModel, UserReviewEditRecordSortField>
            {
                Items = await items.Select(s => new UserReviewEditRecordOverviewModel
                {
                    ExamineId = s.ExamineId.Value,
                    State = s.State,
                    EntryId = s.Examine.Entry.Id,
                    EntryName = s.Examine.Entry.DisplayName,
                    Operation = s.Examine.Operation,
                    UserId = s.Examine.ApplicationUserId,
                    UserName = s.Examine.ApplicationUser.UserName,
                    ReviewedTime = s.ReviewedTime
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }
        /// <summary>
        /// 获取当前用户是否可访问审核列表。
        /// </summary>
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<bool>> GetExamineAccess(CancellationToken cancellationToken)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            if (user == null)
                return Unauthorized();

            return _userService.CheckCurrentUserRole("Admin")
                || await GetCertifiedEntryIdAsync(user.Id, cancellationToken) != null;
        }

        private Task<int?> GetCertifiedEntryIdAsync(string userId, CancellationToken cancellationToken) =>
            _userCertificationRepository.GetAll().AsNoTracking()
                .Where(certification => certification.ApplicationUserId == userId && certification.EntryId != null)
                .Select(certification => certification.EntryId)
                .FirstOrDefaultAsync(cancellationToken);

        /// <summary>
        /// 获取用户有权限查看的所有审核记录。
        /// </summary>
        [Authorize]
        [HttpPost]
        public async Task<QueryResultModel<ExamineOverviewModel, ExamineSortField>> ListExamines(QueryParameterModel<ExamineSortField> model, [FromQuery] bool bannersOnly = false)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            var _query = _examineRepository.GetAll().Include(s => s.ApplicationUser).AsNoTracking();

            //若不是管理员 则检查认证词条
            if (_userService.CheckCurrentUserRole("Admin") == false)
            {
                var certifiedEntryId = await GetCertifiedEntryIdAsync(user.Id, HttpContext.RequestAborted);
                if (certifiedEntryId == null)
                {
                    _query = _query.Where(s => false);
                }
                else
                {
                    _query = _query.Where(s => s.EntryId == certifiedEntryId);
                }
            }
            if (bannersOnly)
                _query = _query.Where(e => e.Operation == Operation.SubmitHomeBanner);
            var (items, total) = await _queryService.QueryAsync<Examine, ExamineSortField>(_query.AsSingleQuery(), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.ApplicationUser.UserName.Contains(model.SearchText) || s.Comments.Contains(model.SearchText) || s.PassedAdminName.Contains(model.SearchText)), ListExaminesSorting);

            return new QueryResultModel<ExamineOverviewModel, ExamineSortField>
            {
                Items = await items.Select(s => new ExamineOverviewModel
                {
                    Id = s.Id,
                    Operation = s.Operation,
                    IsPassed = s.IsPassed,
                    PassedTime = s.PassedTime,
                    ApplyTime = s.ApplyTime,
                    Comments = s.Comments,
                    ApplicationUserId = s.ApplicationUserId,
                    UserName = s.ApplicationUser.UserName,
                    PassedAdminName = s.PassedAdminName,
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }
    }
}
