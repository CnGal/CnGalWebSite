using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Almanacs;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.BackUpArchives;
using CnGalWebSite.DataModel.ViewModel.Commodities;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Expo;
using CnGalWebSite.DataModel.ViewModel.Favorites;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Lotteries;
using CnGalWebSite.DataModel.ViewModel.News;
using CnGalWebSite.DataModel.ViewModel.OperationRecords;
using CnGalWebSite.DataModel.ViewModel.Others;
using CnGalWebSite.DataModel.ViewModel.Peripheries;
using CnGalWebSite.DataModel.ViewModel.PlayedGames;
using CnGalWebSite.DataModel.ViewModel.Questionnaires;
using CnGalWebSite.DataModel.ViewModel.Ranks;
using CnGalWebSite.DataModel.ViewModel.Recommends;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.DataModel.ViewModel.Steam;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.DataModel.ViewModel.Videos;

using CnGalWebSite.SDK.MainSite.Models;

namespace CnGalWebSite.SDK.MainSite.Abstractions;

public interface IAdminQueryService
{
    /// <summary>
    /// 获取 API Server 静态概览数据。
    /// </summary>
    Task<SdkResult<ServerStaticOverviewModel>> GetServerOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取 API Server 动态概览数据。
    /// </summary>
    Task<SdkResult<ServerRealTimeOverviewModel>> GetServerRealTimeOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取用户数据概览。
    /// </summary>
    Task<SdkResult<UserDataOverviewModel>> GetUserDataOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询评论列表（服务端分页）。
    /// </summary>
    Task<SdkResult<QueryResultModel<CommentOverviewModel, CommentSortField>>> GetCommentsAsync(
        QueryParameterModel<CommentSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询词条列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<EntryOverviewModel, EntrySortField>>> GetEntriesAsync(
        QueryParameterModel<EntrySortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询文章列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ArticleOverviewModel, ArticleSortField>>> GetArticlesAsync(
        QueryParameterModel<ArticleSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询视频列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<VideoOverviewModel, VideoSortField>>> GetVideosAsync(
        QueryParameterModel<VideoSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询标签列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<TagOverviewModel, TagSortField>>> GetTagsAsync(
        QueryParameterModel<TagSortField> parameter,
        CancellationToken cancellationToken = default);

    Task<SdkResult<QueryResultModel<AiTagRuleOverviewModel, AiTagRuleSortField>>> GetAiTagRulesAsync(
        QueryParameterModel<AiTagRuleSortField> parameter,
        CancellationToken cancellationToken = default);

    Task<SdkResult<AiTagCoverageModel>> GetAiTagCoverageAsync(int tagId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询用户列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<UserOverviewModel, UserSortField>>> GetUsersAsync(
        QueryParameterModel<UserSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询消息列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<MessageOverviewModel, MessageSortField>>> GetMessagesAsync(
        QueryParameterModel<MessageSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询收藏夹列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<FavoriteFolderOverviewModel, FavoriteFolderSortField>>> GetFavoriteFoldersAsync(
        QueryParameterModel<FavoriteFolderSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询备份列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<BackUpArchiveOverviewModel, BackUpArchiveSortField>>> GetBackUpArchivesAsync(
        QueryParameterModel<BackUpArchiveSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询商店信息列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<StoreInfoOverviewModel, StoreInfoSortField>>> GetStoreInfoListAsync(
        QueryParameterModel<StoreInfoSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取商店信息编辑模型。
    /// </summary>
    Task<SdkResult<StoreInfoEditModel>> GetStoreInfoEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询推荐列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<RecommendOverviewModel, RecommendSortField>>> GetRecommendsAsync(
        QueryParameterModel<RecommendSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取推荐编辑模型。
    /// </summary>
    Task<SdkResult<RecommendEditModel>> GetRecommendEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询年鉴列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<AlmanacOverviewModel, AlmanacSortField>>> GetAlmanacsAsync(
        QueryParameterModel<AlmanacSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询抽奖列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<LotteryOverviewModel, LotterySortField>>> GetLotteriesAsync(
        QueryParameterModel<LotterySortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询抽奖参与用户列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<LotteryUserOverviewModel, LotteryUserSortField>>> GetLotteryUsersAsync(
        long lotteryId,
        QueryParameterModel<LotteryUserSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取抽奖中奖用户列表（含地址信息）。
    /// </summary>
    Task<SdkResult<List<WinnerOverviewModel>>> GetLotteryWinnersAsync(
        long lotteryId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询周边列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<PeripheryOverviewModel, PeripherySortField>>> GetPeripheriesAsync(
        QueryParameterModel<PeripherySortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询投票列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<VoteOverviewModel, VoteSortField>>> GetVotesAsync(
        QueryParameterModel<VoteSortField> parameter,
        CancellationToken cancellationToken = default);

    // ─── 网站设置 ───

    /// <summary>
    /// 分页查询轮播图列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<CarouselOverviewModel, CarouselSortField>>> GetCarouselsAsync(
        QueryParameterModel<CarouselSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询友情链接列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<FriendLinkOverviewModel, FriendLinkSortField>>> GetFriendLinksAsync(
        QueryParameterModel<FriendLinkSortField> parameter,
        CancellationToken cancellationToken = default);

    Task<SdkResult<CarouselEditModel>> GetCarouselEditAsync(int id, CancellationToken cancellationToken = default);
    
    Task<SdkResult<FriendLinkEditModel>> GetFriendLinkEditAsync(int id, CancellationToken cancellationToken = default);

    // ─── 动态/周报 ───

    /// <summary>
    /// 分页查询游戏动态列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<GameNewsOverviewModel, GameNewsSortField>>> GetGameNewsAsync(
        QueryParameterModel<GameNewsSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询周报列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<WeeklyNewsOverviewModel, WeeklyNewsSortField>>> GetWeeklyNewsAsync(
        QueryParameterModel<WeeklyNewsSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取单条动态的编辑模型。
    /// </summary>
    Task<SdkResult<EditGameNewsModel>> GetGameNewsEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取单条周报的编辑模型。
    /// </summary>
    Task<SdkResult<EditWeeklyNewsModel>> GetWeeklyNewsEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取动态预览（文章视图模型）。
    /// </summary>
    Task<SdkResult<ArticleViewModel>> GetGameNewsPreviewAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取周报预览（文章视图模型）。
    /// </summary>
    Task<SdkResult<ArticleViewModel>> GetWeeklyNewsPreviewAsync(
        long id,
        CancellationToken cancellationToken = default);

    // ─── 展会管理 ───

    /// <summary>
    /// 分页查询展会活动列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoActivityOverviewModel, ExpoActivitySortField>>> GetExpoActivitiesAsync(
        QueryParameterModel<ExpoActivitySortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询展会票根列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoTicketOverviewModel, ExpoTicketSortField>>> GetExpoTicketsAsync(
        QueryParameterModel<ExpoTicketSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取展会活动编辑模型。
    /// </summary>
    Task<SdkResult<ExpoActivityEditModel>> GetExpoActivityEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取展会票根编辑模型。
    /// </summary>
    Task<SdkResult<ExpoTicketEditModel>> GetExpoTicketEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 生成展会票根分享链接与加密ID。
    /// </summary>
    Task<SdkResult<ExpoTicketShareLinkModel>> GenerateExpoTicketShareLinkAsync(
        long ticketId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询展会游戏列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoGameOverviewModel, ExpoGameSortField>>> GetExpoGamesAsync(
        QueryParameterModel<ExpoGameSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取展会游戏编辑模型。
    /// </summary>
    Task<SdkResult<ExpoGameEditModel>> GetExpoGameEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询展会标签列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoTagOverviewModel, ExpoTagSortField>>> GetExpoTagsExpoAsync(
        QueryParameterModel<ExpoTagSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取展会标签编辑模型。
    /// </summary>
    Task<SdkResult<ExpoTagEditModel>> GetExpoTagEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询展会任务列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoTaskOverviewModel, ExpoTaskSortField>>> GetExpoTasksAsync(
        QueryParameterModel<ExpoTaskSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询展会奖项列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoAwardOverviewModel, ExpoAwardSortField>>> GetExpoAwardsAsync(
        QueryParameterModel<ExpoAwardSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取展会奖项编辑模型。
    /// </summary>
    Task<SdkResult<ExpoAwardEditModel>> GetExpoAwardEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询展会奖品列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<ExpoPrizeOverviewModel, ExpoPrizeSortField>>> GetExpoPrizesAsync(
        QueryParameterModel<ExpoPrizeSortField> parameter,
        CancellationToken cancellationToken = default);

    // ─── 问卷管理 ───

    /// <summary>
    /// 分页查询问卷列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<QuestionnaireOverviewModel, QuestionnaireSortField>>> GetQuestionnairesAsync(
        QueryParameterModel<QuestionnaireSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取问卷编辑模型。
    /// </summary>
    Task<SdkResult<EditQuestionnaireModel>> GetQuestionnaireEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取问卷统计信息。
    /// </summary>
    Task<SdkResult<QuestionnaireStatisticsModel>> GetQuestionnaireStatisticsAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取问卷用户回答列表。
    /// </summary>
    Task<SdkResult<UserResponseListModel>> GetUserResponseListAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取用户回答详情。
    /// </summary>
    Task<SdkResult<UserResponseDetailModel>> GetUserResponseDetailAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取问卷题目分析数据。
    /// </summary>
    Task<SdkResult<QuestionAnalysisModel>> GetQuestionAnalysisAsync(
        long id,
        CancellationToken cancellationToken = default);

    // ─── 小卖铺 ───

    /// <summary>
    /// 分页查询商品列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<CommodityOverviewModel, CommoditySortField>>> GetCommoditiesAsync(
        QueryParameterModel<CommoditySortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询兑换码列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<CommodityCodeOverviewModel, CommodityCodeSortField>>> GetCommodityCodesAsync(
        QueryParameterModel<CommodityCodeSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取商品编辑模型。
    /// </summary>
    Task<SdkResult<CommodityEditModel>> GetCommodityEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取兑换码编辑模型。
    /// </summary>
    Task<SdkResult<CommodityCodeEditModel>> GetCommodityCodeEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    // ─── 词条子功能 ───

    /// <summary>
    /// 分页查询游玩记录列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<GameRecordOverviewModel, GameRecordSortField>>> GetPlayedGamesAsync(
        QueryParameterModel<GameRecordSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询基础信息类型列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<EntryInformationTypeOverviewModel, EntryInformationTypeSortField>>> GetEntryInformationTypesAsync(
        QueryParameterModel<EntryInformationTypeSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取基础信息类型编辑模型。
    /// </summary>
    Task<SdkResult<EntryInformationTypeEditModel>> GetEntryInformationTypeEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    // ─── 用户子功能 ───

    /// <summary>
    /// 分页查询头衔列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<RankOverviewModel, RankSortField>>> GetRanksAsync(
        QueryParameterModel<RankSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取头衔编辑模型。
    /// </summary>
    Task<SdkResult<RankEditModel>> GetRankEditAsync(
        long id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询用户认证列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<UserCertificationOverviewModel, UserCertificationSortField>>> GetUserCertificationsAsync(
        QueryParameterModel<UserCertificationSortField> parameter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 分页查询操作记录列表。
    /// </summary>
    Task<SdkResult<QueryResultModel<OperationRecordOverviewModel, OperationRecordSortField>>> GetOperationRecordsAsync(
        QueryParameterModel<OperationRecordSortField> parameter,
        CancellationToken cancellationToken = default);

    // ─── 数据图表 ───

    /// <summary>
    /// 获取折线图数据。
    /// </summary>
    Task<SdkResult<LineChartModel>> GetLineChartAsync(
        LineChartType type, DateTime afterTime, DateTime beforeTime,
        CancellationToken cancellationToken = default);
}
