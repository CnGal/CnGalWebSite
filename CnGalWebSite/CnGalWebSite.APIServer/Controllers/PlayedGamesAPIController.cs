using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Lotteries;
using CnGalWebSite.APIServer.Application.OperationRecords;
using CnGalWebSite.APIServer.Application.PlayedGames;
using CnGalWebSite.APIServer.Application.SteamInfors;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.ExamineX;
using CnGalWebSite.Core.Models;
using CnGalWebSite.Core.Services.Query;
using CnGalWebSite.DataModel.ExamineModel;
using CnGalWebSite.DataModel.ExamineModel.PlayedGames;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.PlayedGames;
using CnGalWebSite.DataModel.ViewModel.Space;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
    [Route("api/playedgame/[action]")]
    public class PlayedGamesAPIController : ControllerBase
    {
        private static readonly SortMap<PlayedGame, GameRecordSortField> ListSorting =
            new SortMap<PlayedGame, GameRecordSortField>(GameRecordSortField.Id, GameRecordSortField.Id)
            .Add(GameRecordSortField.Id, s => s.Id)
            .Add(GameRecordSortField.ShowPublicly, s => s.ShowPublicly)
            .Add(GameRecordSortField.TotalSocre, s => s.TotalSocre)
            .Add(GameRecordSortField.IsHidden, s => s.IsHidden)
            .Add(GameRecordSortField.LastEditTime, s => s.LastEditTime)
            .Add(GameRecordSortField.PlayImpressions, s => s.PlayImpressions)
            .Add(GameRecordSortField.Type, s => s.Type)
            .Add(GameRecordSortField.GameId, s => s.Entry.Id)
            .Add(GameRecordSortField.GameName, s => s.Entry.Name)
            .Add(GameRecordSortField.UserName, s => s.ApplicationUser.UserName)
            .Add(GameRecordSortField.UserId, s => s.ApplicationUser.Id);



        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<SteamAppRreview, int> _steamAppRreviewRepository;
        private readonly IRepository<PlayedGame, long> _playedGameRepository;
        private readonly IRepository<ApplicationUser, string> _userRepository;
        private readonly IRepository<Examine, string> _examineRepository;
        private readonly IAppHelper _appHelper;
        private readonly ISteamInforService _steamInforService;
        private readonly IPlayedGameService _playedGameService;
        private readonly IExamineService _examineService;
        private readonly IUserService _userService;
        private readonly ILogger<PlayedGamesAPIController> _logger;
        private readonly IOperationRecordService _operationRecordService;
        private readonly IEditRecordService _editRecordService;
        private readonly IQueryService _queryService;
        private readonly IRepository<Lottery, long> _lotteryRepository;
        private readonly ILotteryService _lotteryService;
        private readonly IAiContentService _aiContentService;

        private readonly EditRecordUnitOfWork _editWork;

        public PlayedGamesAPIController(IPlayedGameService playedGameService, ISteamInforService steamInforService, IRepository<ApplicationUser, string> userRepository, IRepository<Lottery, long> lotteryRepository, ILotteryService lotteryService,
        ILogger<PlayedGamesAPIController> logger, IOperationRecordService operationRecordService, IEditRecordService editRecordService, IQueryService queryService, IRepository<SteamAppRreview, int> steamAppRreviewRepository,
        IRepository<PlayedGame, long> playedGameRepository, IAppHelper appHelper, IRepository<Entry, int> entryRepository, IExamineService examineService, IUserService userService, IRepository<Examine, string> examineRepository,
        IAiContentService aiContentService, EditRecordUnitOfWork editWork)
        {
            _editWork = editWork;
            _entryRepository = entryRepository;
            _appHelper = appHelper;
            _playedGameRepository = playedGameRepository;
            _playedGameService = playedGameService;
            _steamInforService = steamInforService;
            _userRepository = userRepository;

            _examineService = examineService;
            _userService = userService;
            _examineRepository = examineRepository;
            _logger = logger;
            _operationRecordService = operationRecordService;
            _editRecordService = editRecordService;
            _queryService = queryService;
            _steamAppRreviewRepository = steamAppRreviewRepository;
            _lotteryRepository = lotteryRepository;
            _lotteryService = lotteryService;
            _aiContentService = aiContentService;
        }

        /// <summary>
        /// 按审核记录恢复作者的游玩感想，游戏编号以游玩记录关联的词条为准。
        /// </summary>
        /// <param name="reEditId">作者选择的驳回审核编号。</param>
        [HttpGet("{reEditId:long}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<GameReEditForm>> GetReEditFormAsync(long reEditId)
        {
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
            if (user == null) return Unauthorized();
            using var scope = new RecordReadScope(_editWork.Db);
            var record = await _editWork.Db.Examines.SingleOrDefaultAsync(e => e.Id == reEditId &&
                e.ApplicationUserId == user.Id && e.IsPassed == false && e.Operation == Operation.EditPlayedGameMain);
            if (record?.PlayedGameId == null || !SectionQuery.SingleTarget(record)) return NotFound();
            var game = await _playedGameRepository.GetAll().AsNoTracking().Include(g => g.Entry).ThenInclude(e => e.Tags)
                .SingleOrDefaultAsync(g => g.Id == record.PlayedGameId && g.ApplicationUserId == user.Id &&
                    g.Entry.Type == EntryType.Game && !g.Entry.IsHidden);
            if (game?.EntryId == null) return NotFound();
            _playedGameService.UpdatePlayedGameData(game, record);
            var data = new EditGameRecordModel
            {
                GameId = game.EntryId.Value, Type = game.Type, IsHidden = game.IsHidden, ShowPublicly = game.ShowPublicly,
                PlayImpressions = game.PlayImpressions, ScriptSocre = game.ScriptSocre, ShowSocre = game.ShowSocre,
                MusicSocre = game.MusicSocre, PaintSocre = game.PaintSocre, TotalSocre = game.TotalSocre,
                SystemSocre = game.SystemSocre, CVSocre = game.CVSocre, LoadSteamReview = false
            };
            return new GameReEditForm(data, !game.Entry.Tags.Any(t => t.Name == "无配音"),
                new EditRecovery { RecordId = record.Id, Comments = record.Comments, Note = record.Note, Targets = [record.Operation] });
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<EditGameRecordModel>> EditGameRecordAsync(int id)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
            if (user == null) return Unauthorized();

            var entry = await _entryRepository.GetAll().Include(s => s.Releases).FirstOrDefaultAsync(s => s.Type == EntryType.Game && s.Id == id);
            if (entry == null)
            {
                return NotFound("不存在Id：" + id + " 的游戏");
            }

            //获取Steam评价
            var steamIds = entry.Releases.Where(s => s.PublishPlatformType == PublishPlatformType.Steam && string.IsNullOrWhiteSpace(s.Link) == false).Select(s => s.Link);
            var steam = await _steamAppRreviewRepository.FirstOrDefaultAsync(s => s.steamid == user.SteamId && steamIds.Contains(s.appid.ToString()) && string.IsNullOrWhiteSpace(s.review) == false);

            //查找是否已经添加
            var game = await _playedGameRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(s => s.ApplicationUserId == user.Id && s.EntryId == id);
            if (game == null)
            {

                return new EditGameRecordModel
                {
                    GameId = id,
                    PlayImpressions = steam?.review,
                    LoadSteamReview = !string.IsNullOrWhiteSpace(steam?.review)
                };
            }
            else
            {
                var examine = await _examineService.GetUserPlayedGameActiveExamineAsync(game.Id, user.Id, Operation.EditPlayedGameMain);
                if (examine != null)
                {
                    _playedGameService.UpdatePlayedGameData(game, examine);
                }
                return new EditGameRecordModel
                {
                    GameId = id,
                    Type = game.Type,
                    IsHidden = game.IsHidden,
                    ShowPublicly = game.ShowPublicly,
                    PlayImpressions = string.IsNullOrWhiteSpace(game.PlayImpressions) ? steam?.review : game.PlayImpressions,
                    ScriptSocre = game.ScriptSocre,
                    ShowSocre = game.ShowSocre,
                    MusicSocre = game.MusicSocre,
                    PaintSocre = game.PaintSocre,
                    TotalSocre = game.TotalSocre,
                    SystemSocre = game.SystemSocre,
                    CVSocre = game.CVSocre,
                    LoadSteamReview = string.IsNullOrWhiteSpace(steam?.review) == false && string.IsNullOrWhiteSpace(game.PlayImpressions)
                };
            }
        }

        /// <summary>
        /// 编辑游玩记录
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> EditGameRecordAsync(EditGameRecordModel model)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            if (user == null) return Unauthorized();
            var rowId = await _playedGameRepository.GetAll().AsNoTracking()
                .Where(g => g.ApplicationUserId == user.Id && g.EntryId == model.GameId)
                .Select(g => (long?)g.Id).FirstOrDefaultAsync();
            return await _editWork.RunAsync(async () =>
            {
                if (rowId.HasValue) await _editWork.LockAsync<PlayedGame>(rowId.Value);
                else await _editWork.LockAsync<ApplicationUser>(user.Id);
                return await SaveGameAsync(user, model);
            }, result => result.Successful);
        }

        private async Task<Result> SaveGameAsync(ApplicationUser user, EditGameRecordModel model)
        {
            var entry = await _entryRepository.FirstOrDefaultAsync(s => s.Type == EntryType.Game && !s.IsHidden && s.Id == model.GameId);
            if (entry == null)
            {
                return new Result { Successful = false, Error = "不存在Id：" + model.GameId + " 的游戏" };
            }

            //查找是否已经添加
            var game = await _playedGameRepository.GetAll().FirstOrDefaultAsync(s => s.ApplicationUserId == user.Id && s.EntryId == model.GameId);
            var scoreChanged = game == null || game.ScriptSocre != model.ScriptSocre ||
                game.ShowSocre != model.ShowSocre || game.MusicSocre != model.MusicSocre ||
                game.PaintSocre != model.PaintSocre || game.SystemSocre != model.SystemSocre ||
                game.CVSocre != model.CVSocre || game.TotalSocre != model.TotalSocre;
            var impressionsChanged = true;
            if (game != null)
            {
                var current = game;
                var pending = await _examineService.GetUserPlayedGameActiveExamineAsync(game.Id, user.Id, Operation.EditPlayedGameMain);
                if (pending != null)
                {
                    current = new PlayedGame();
                    _playedGameService.UpdatePlayedGameData(current, pending);
                }
                impressionsChanged = current.ShowPublicly != model.ShowPublicly ||
                    (current.PlayImpressions ?? "") != (model.PlayImpressions ?? "");
                if (pending != null && impressionsChanged && game.ShowPublicly == model.ShowPublicly &&
                    (game.PlayImpressions ?? "") == (model.PlayImpressions ?? ""))
                    return new Result { Code = "PENDING_UNCHANGED", Error = "提交值与正式版本相同，原待审稿仍有效。" };
                if (!impressionsChanged && !scoreChanged && game.Type == model.Type && game.IsHidden == model.IsHidden)
                    return new Result { Successful = true, Outcome = "Unchanged" };
            }
            var editedAt = DateTime.Now.ToCstTime();
            if (game == null)
            {
                game = await _playedGameRepository.InsertAsync(new PlayedGame
                {
                    ApplicationUserId = user.Id,
                    Type = model.Type,
                    EntryId = model.GameId,
                    IsHidden = model.IsHidden,

                    ScoreTime = editedAt,
                    LastEditTime = editedAt,

                    ScriptSocre = model.ScriptSocre,
                    ShowSocre = model.ShowSocre,
                    MusicSocre = model.MusicSocre,
                    PaintSocre = model.PaintSocre,
                    TotalSocre = model.TotalSocre,
                    SystemSocre = model.SystemSocre,
                    CVSocre = model.CVSocre,
                });

            }
            else if (scoreChanged || game.Type != model.Type || game.IsHidden != model.IsHidden)
            {
                game.Type = model.Type;
                game.IsHidden = model.IsHidden;
                game.ScriptSocre = model.ScriptSocre;
                game.ShowSocre = model.ShowSocre;
                game.MusicSocre = model.MusicSocre;
                game.PaintSocre = model.PaintSocre;
                game.SystemSocre = model.SystemSocre;
                game.CVSocre = model.CVSocre;
                game.TotalSocre = model.TotalSocre;
                game.LastEditTime = editedAt;

                game = await _playedGameRepository.UpdateAsync(game);

            }

            if (scoreChanged)
            {
                try
                {
                    await _operationRecordService.AddOperationRecord(OperationRecordType.Score, entry.Id.ToString(), user, model.Identification, HttpContext);
                }
                catch (ConfigurationException ex)
                {
                    _logger.LogWarning("Skipping operation record due to configuration: {Section}", ex.Section);
                }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "用户 {Name}({Id})身份识别失败", user.UserName, user.Id);
                }
            }

            if (!impressionsChanged || game.ShowPublicly == model.ShowPublicly && model.PlayImpressions == game.PlayImpressions)
            {
                return new Result { Successful = true };
            }

            // 周年庆活动
            //if(string.IsNullOrWhiteSpace(model.PlayImpressions) == false)
            //{
            //    // 有评语 且绑定Steam
            //    if(user.SteamId != null)
            //    {
            //        await _userService.TryAddGCoins(user.Id, UserIntegralSourceType.AnniversariesShare, 1, null);
            //    }
            //}

            //判断是否需要参与抽奖
            if (string.IsNullOrWhiteSpace(game.PlayImpressions) == false)
            {
                var lotteries = await _lotteryRepository.GetAll().AsNoTracking().Where(s => s.BeginTime < editedAt && s.IsEnd == false && s.ConditionType == LotteryConditionType.NewGameRecord && s.IsHidden == false).ToListAsync();
                foreach (var item in lotteries)
                {
                    try
                    {
                        await _lotteryService.AddUserToLottery(item, user, HttpContext, model.Identification);
                    }
                    catch (ConfigurationException ex)
                    {
                        _logger.LogWarning("Skipping ancillary lottery due to configuration: {Section}", ex.Section);
                    }
                    catch
                    { }

                }
            }



            //不公开或没有感想 都可以直接保存

            if (model.ShowPublicly == false || string.IsNullOrWhiteSpace(model.PlayImpressions))
            {
                game.ShowPublicly = model.ShowPublicly;
                game.PlayImpressions = model.PlayImpressions;
                game.LastEditTime = editedAt;

                game = await _playedGameRepository.UpdateAsync(game);

                //删除待审核记录
                await _examineRepository.GetAll().Where(s => s.PlayedGameId == game.Id && s.ApplicationUserId == user.Id && s.IsPassed == null && s.Operation == Operation.EditPlayedGameMain).ExecuteDeleteAsync();


                return new Result { Successful = true };
            }

            //有感想且公开

            var playedGameMain = new PlayedGameMain
            {
                PlayImpressions = model.PlayImpressions,
                ShowPublicly = model.ShowPublicly
            };

            //保存并尝试应用审核记录
            await _editRecordService.SaveAndApplyEditRecord(game, user, playedGameMain, Operation.EditPlayedGameMain, "");

            return new Result { Successful = true };
        }

        /// <summary>
        /// 折叠游戏记录
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> HiddenGameRecord(HiddenGameRecordModel model)
        {
            if (_userService.CheckCurrentUserRole("Admin"))
            {
                await _playedGameRepository.GetAll().Where(s => model.PlayedGameIds.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(s => s.IsHidden, b => model.IsHidden));
            }
            else
            {
                //获取当前用户ID
                var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

                await _playedGameRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && model.GameIds.Contains(s.EntryId)).ExecuteUpdateAsync(s => s.SetProperty(s => s.IsHidden, b => model.IsHidden));


            }
            return new Result { Successful = true };
        }

        /// <summary>
        /// 公开游戏记录
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult<Result>> ShowPubliclyGameRecord(HiddenGameRecordModel model)
        {
            if (_userService.CheckCurrentUserRole("Admin"))
            {
                await _playedGameRepository.GetAll().Where(s => model.PlayedGameIds.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(s => s.ShowPublicly, b => model.IsHidden));
            }
            else
            {
                //获取当前用户ID
                var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

                await _playedGameRepository.GetAll().Where(s => s.ApplicationUserId == user.Id && model.GameIds.Contains(s.EntryId)).ExecuteUpdateAsync(s => s.SetProperty(s => s.ShowPublicly, b => model.IsHidden));

            }
            return new Result { Successful = true };
        }

        /// <summary>
        ///
        /// 获取当前用户的游戏记录
        /// </summary>
        /// <returns></returns>
        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<List<GameRecordViewModel>>> GetUserGameRecordsAsync(string id, [FromQuery] AiContentMode aiMode = AiContentMode.None)
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            var objectUser = await _userRepository.FirstOrDefaultAsync(s => s.Id == id);

            if (objectUser == null)
            {
                return NotFound("未找到该用户");
            }

            var isCurrentUser = user != null && objectUser.Id == user.Id;

            if (objectUser.IsShowGameRecord == false && isCurrentUser == false)
            {
                return NotFound("该用户的游玩记录未公开");
            }

            //获取词条
            var gamesQuery = _playedGameRepository.GetAll().AsNoTracking()
                .Include(s => s.Entry).ThenInclude(s => s.Tags)
                .Where(s => string.IsNullOrWhiteSpace(s.Entry.Name) == false && s.Entry.IsHidden == false)
                .Where(s => s.ApplicationUserId == id)
                .Where(s => isCurrentUser || (!s.IsHidden && s.ShowPublicly));

            if (isCurrentUser && aiMode is AiContentMode.Hide or AiContentMode.Only)
                aiMode = AiContentMode.None;

            var aiGameIds = aiMode == AiContentMode.Mask
                ? await _aiContentService.GetAiGameIdsAsync(HttpContext.RequestAborted)
                : null;
            var aiGameQuery = aiMode is AiContentMode.Hide or AiContentMode.Only
                ? await _aiContentService.QueryAiGameIdsAsync(HttpContext.RequestAborted)
                : null;
            gamesQuery = aiMode switch
            {
                AiContentMode.Hide => gamesQuery.Where(s => !s.EntryId.HasValue || !aiGameQuery.Contains(s.EntryId.Value)),
                AiContentMode.Only => gamesQuery.Where(s => s.EntryId.HasValue && aiGameQuery.Contains(s.EntryId.Value)),
                _ => gamesQuery,
            };

            var games = await gamesQuery.ToListAsync(HttpContext.RequestAborted);

            var gameIds = games.Select(s => s.Id).ToList();
            //提前加载预览
            //获取审核记录
            if (isCurrentUser)
            {
                var examines = await _examineRepository.GetAllListAsync(s => s.PlayedGameId != null && gameIds.Contains(s.PlayedGameId.Value) && s.ApplicationUserId == objectUser.Id
                  && (s.Operation == Operation.EditPlayedGameMain) && s.IsPassed == null);

                foreach (var item in examines)
                {
                    _playedGameService.UpdatePlayedGameData(games.FirstOrDefault(s => s.Id == item.PlayedGameId.Value), item);
                }
            }

            var model = new List<GameRecordViewModel>();

            foreach (var item in games.OrderByDescending(s => s.PlayDuration))
            {
                model.Add(new GameRecordViewModel
                {
                    GameBriefIntroduction = item.Entry.BriefIntroduction,
                    IsInSteam = item.IsInSteam,
                    GameId = item.EntryId ?? 0,
                    GameImage = _appHelper.GetImagePath(item.Entry.MainPicture, "app.png"),
                    GameName = item.Entry.Name,
                    PlayDuration = item.PlayDuration,
                    Type = item.Type,
                    PlayImpressions = isCurrentUser ? item.PlayImpressions : "",
                    IsHidden = item.IsHidden,
                    MusicSocre = item.MusicSocre,
                    ScriptSocre = item.ScriptSocre,
                    ShowSocre = item.ShowSocre,
                    PaintSocre = item.PaintSocre,
                    TotalSocre = item.TotalSocre,
                    ShowPublicly = item.ShowPublicly,
                    SystemSocre = item.SystemSocre,
                    CVSocre = item.CVSocre,
                    IsDubbing = item.Entry.Tags.Any(s => s.Name == "无配音") == false,
                    IsAiGenerated = aiMode == AiContentMode.Mask && aiGameIds.Contains(item.EntryId ?? 0)
                });
            }

            return model;
        }

        /// <summary>
        ///
        /// 获取当前用户的所有Steam库中游戏Id
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [Authorize]
        public async Task<ActionResult<List<int>>> GetUserGameIdsAsync()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            //获取词条
            var gameIds = await _playedGameRepository.GetAll().AsNoTracking().Where(s => s.ApplicationUserId == user.Id && s.EntryId != null).Select(s => s.EntryId.Value).ToListAsync();


            return gameIds;
        }

        [HttpPost]
        public async Task<ActionResult<Result>> RefreshPlayedGameSteamInfor()
        {
            //获取当前用户ID
            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);

            if (await _steamInforService.UpdateUserSteam(user) == false)
            {
                return new Result { Successful = false, Error = "无法获取Steam信息" };
            }

            return new Result { Successful = true };
        }

        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<PlayedGameOverviewModel>> GetPlayedGameOverview(int id)
        {
            var cancellationToken = HttpContext.RequestAborted;
            var entry = await _entryRepository.GetAll().AsNoTracking()
                // 评价卡片展示完整评分或公开感想，单纯入库/标记游玩的记录无需加载。
                .Include(s => s.PlayedGames.Where(score => score.ShowPublicly && score.ApplicationUserId != null &&
                    ((score.MusicSocre != 0 && score.ShowSocre != 0 && score.TotalSocre != 0 &&
                      score.PaintSocre != 0 && score.ScriptSocre != 0 && score.CVSocre != 0 && score.SystemSocre != 0) ||
                     !string.IsNullOrWhiteSpace(score.PlayImpressions))))
                .ThenInclude(s => s.ApplicationUser)
                .Include(s => s.Tags)
                .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

            if (entry == null)
            {
                return NotFound("未找到该词条");
            }
            if (entry.Type != EntryType.Game)
            {
                return NotFound("只有游戏才有评分");
            }

            var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
            var userScore = user == null ? null : await _playedGameRepository.GetAll().AsNoTracking()
                .FirstOrDefaultAsync(s => s.ApplicationUserId == user.Id && s.EntryId == entry.Id, cancellationToken);

            var scoreUsers = entry.PlayedGames.Select(score => score.ApplicationUser);
            if (userScore != null)
            {
                scoreUsers = scoreUsers.Append(user);
            }

            var userSummaries = await _userService.GetUserSummariesAsync(scoreUsers, cancellationToken);
            var model = new PlayedGameOverviewModel
            {
                Game = _appHelper.GetEntryInforTipViewModel(entry),
                IsDubbing = entry.Tags?.Any(tag => tag.Name == "无配音") != true,
                UserScores = entry.PlayedGames
                    .Select(score => CreateOverviewUserScore(score, userSummaries[score.ApplicationUserId]))
                    .ToList(),
            };

            var gameScores = await _playedGameService.GetGameScores(entry.Id);
            if (gameScores != null)
            {
                model.GameTotalScores.ScriptSocre = gameScores.AllScriptSocre;
                model.GameTotalScores.TotalSocre = gameScores.AllTotalSocre;
                model.GameTotalScores.ShowSocre = gameScores.AllShowSocre;
                model.GameTotalScores.MusicSocre = gameScores.AllMusicSocre;
                model.GameTotalScores.PaintSocre = gameScores.AllPaintSocre;
                model.GameTotalScores.SystemSocre = gameScores.AllSystemSocre;
                model.GameTotalScores.CVSocre = gameScores.AllCVSocre;

                model.GameReviewsScores.ScriptSocre = gameScores.FilterScriptSocre;
                model.GameReviewsScores.TotalSocre = gameScores.FilterTotalSocre;
                model.GameReviewsScores.ShowSocre = gameScores.FilterShowSocre;
                model.GameReviewsScores.MusicSocre = gameScores.FilterMusicSocre;
                model.GameReviewsScores.PaintSocre = gameScores.FilterPaintSocre;
                model.GameReviewsScores.SystemSocre = gameScores.FilterSystemSocre;
                model.GameReviewsScores.CVSocre = gameScores.FilterCVSocre;
            }

            if (userScore != null)
            {
                var examine = await _examineRepository.GetAll().AsNoTracking().FirstOrDefaultAsync(
                    s => s.PlayedGameId == userScore.Id && s.ApplicationUserId == user.Id &&
                         s.Operation == Operation.EditPlayedGameMain && s.IsPassed == null, cancellationToken);
                if (examine != null)
                {
                    _playedGameService.UpdatePlayedGameData(userScore, examine);
                }

                var current = model.UserScores.FirstOrDefault(s => s.User.Id == user.Id);
                if (current == null)
                {
                    current = CreateOverviewUserScore(userScore, userSummaries[user.Id]);
                    current.IsPersonalOnly = true;
                    model.UserScores.Add(current);
                }


                current.PlayImpressions = userScore.PlayImpressions;
                model.IsCurrentUserScorePublic = userScore.ShowPublicly;

                model.CurrentUserId = user.Id;
                model.IsCurrentUserScoreExist = true;

            }

            return model;
        }

        private static PlayedGameUserScoreModel CreateOverviewUserScore(PlayedGame score, UserInforViewModel user) =>
            new PlayedGameUserScoreModel
            {
                Socres = new PlayedGameScoreModel
                {
                    ScriptSocre = score.ScriptSocre,
                    ShowSocre = score.ShowSocre,
                    MusicSocre = score.MusicSocre,
                    PaintSocre = score.PaintSocre,
                    TotalSocre = score.TotalSocre,
                    SystemSocre = score.SystemSocre,
                    CVSocre = score.CVSocre,
                },
                LastEditTime = score.LastEditTime,
                PlayImpressions = score.PlayImpressions,
                User = user,
            };

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<PlayedGameUserScoreRandomModel>>> GetRandomUserScoresAsync()
        {
            var cancellationToken = HttpContext.RequestAborted;
            var games = await _playedGameRepository.GetAll().AsNoTracking()
                .Where(s => s.Entry != null && s.ApplicationUser != null)
                .Where(s => s.ShowPublicly && s.MusicSocre != 0 && s.PaintSocre != 0 && s.SystemSocre != 0 && s.ScriptSocre != 0 && s.TotalSocre != 0 && string.IsNullOrWhiteSpace(s.PlayImpressions) == false && s.PlayImpressions.Length > ToolHelper.MinValidPlayImpressionsLength)
                .OrderBy(x => EF.Functions.Random())
                .Take(30)
                // 直接判断标签，避免拆分查询加载 Tags 时再次随机抽样。
                .Select(s => new
                {
                    Score = s,
                    s.ApplicationUser,
                    GameId = s.Entry.Id,
                    GameName = s.Entry.Name,
                    IsDubbing = !s.Entry.Tags.Any(tag => tag.Name == "无配音"),
                })
                .ToListAsync(cancellationToken);
            var userSummaries = await _userService.GetUserSummariesAsync(games.Select(game => game.ApplicationUser), cancellationToken);
            var model = new List<PlayedGameUserScoreRandomModel>();
            foreach (var game in games)
            {
                var item = game.Score;
                var temp = new PlayedGameUserScoreRandomModel
                {
                    Socres = new PlayedGameScoreModel
                    {
                        ScriptSocre = item.ScriptSocre,
                        ShowSocre = item.ShowSocre,
                        MusicSocre = item.MusicSocre,
                        PaintSocre = item.PaintSocre,
                        TotalSocre = item.TotalSocre,
                        SystemSocre = item.SystemSocre,
                        CVSocre = item.CVSocre,

                    },
                    LastEditTime = item.LastEditTime,
                    PlayImpressions = item.PlayImpressions,
                    User = userSummaries[game.ApplicationUser.Id],
                    GameId = game.GameId,
                    GameName = game.GameName,
                    IsDubbing = game.IsDubbing,
                };

                model.Add(temp);
            }

            return model;
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<QueryResultModel<GameRecordOverviewModel, GameRecordSortField>> List(QueryParameterModel<GameRecordSortField> model)
        {
            var (items, total) = await _queryService.QueryAsync<PlayedGame, GameRecordSortField>(_playedGameRepository.GetAll().AsSingleQuery().Include(s => s.ApplicationUser).Include(s => s.Entry).Where(s => s.Entry != null && s.ApplicationUser != null), model,
                s => string.IsNullOrWhiteSpace(model.SearchText) || (s.PlayImpressions.Contains(model.SearchText)), ListSorting);

            return new QueryResultModel<GameRecordOverviewModel, GameRecordSortField>
            {
                Items = await items.Select(s => new GameRecordOverviewModel
                {
                    Id = s.Id,
                    ShowPublicly = s.ShowPublicly,
                    TotalSocre = s.TotalSocre,
                    IsHidden = s.IsHidden,
                    LastEditTime = s.LastEditTime,
                    PlayImpressions = s.PlayImpressions,
                    Type = s.Type,
                    GameId = s.Entry.Id,
                    GameName = s.Entry.Name,
                    UserName = s.ApplicationUser.UserName,
                    UserId = s.ApplicationUser.Id,
                }).ToListAsync(),
                Total = total,
                Parameter = model
            };
        }


    }
}
