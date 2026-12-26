using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CnGalWebSite.APIServer.Application.Home;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Result = CnGalWebSite.DataModel.Model.Result;

namespace CnGalWebSite.APIServer.Controllers;

public partial class ExaminesAPIController
{
    private IQueryable<Entry> BannerGames => _unitOfWork.Db.Entries.AsNoTracking()
        .Where(e => e.Type == EntryType.Game && !e.IsHidden && e.Name != null && e.Name != "");

    [HttpGet]
    public async Task<List<BannerGame>> SearchBannerGames(string query)
    {
        var term = query?.Trim();
        if (string.IsNullOrEmpty(term) || term.Length > 100) return [];
        int.TryParse(term, out var id);
        return await BannerGames.Where(e => e.Id == id || e.Name.Contains(term) || e.DisplayName.Contains(term))
            .OrderByDescending(e => e.Id == id).ThenBy(e => e.Name).Take(12)
            .Select(e => new BannerGame { Id = e.Id, Name = e.DisplayName == null || e.DisplayName == "" ? e.Name : e.DisplayName })
            .ToListAsync();
    }

    [HttpGet]
    public async Task<ActionResult<BannerGame>> GetBannerGame(int id)
    {
        var game = await FindBannerGameAsync(id);
        return game == null ? NotFound() : game;
    }

    private async Task<BannerGame> FindBannerGameAsync(int id)
    {
        var game = await BannerGames.Include(g => g.Releases).SingleOrDefaultAsync(g => g.Id == id);
        if (game == null) return null;
        return new BannerGame
        {
            Id = game.Id, Name = string.IsNullOrWhiteSpace(game.DisplayName) ? game.Name : game.DisplayName,
            ReleaseAt = game.PubulishTime,
            Cover = _appHelper.GetImagePath(game.MainPicture, "app.png"),
            BriefIntroduction = game.BriefIntroduction,
            Releases = game.Releases.OrderByDescending(r => r.Time).Select(r => new BannerRelease
            {
                Name = ReleaseLabel(r),
                Date = r.Time, Link = UrlSafety.GetSafeHref(r.Link)
            }).ToList()
        };
    }

    private static string ReleaseLabel(GameRelease release)
    {
        var version = release.Type switch
        {
            GameReleaseType.Demo => "试玩版",
            GameReleaseType.EA => "抢先体验版",
            _ => release.Type.GetDisplayName()
        };
        var platform = release.PublishPlatformName?.Trim();
        if (string.IsNullOrEmpty(platform) && release.PublishPlatformType != PublishPlatformType.Other)
            platform = release.PublishPlatformType.GetDisplayName();
        return string.IsNullOrEmpty(platform) ? version : $"{version} · {platform}";
    }

    internal static string ValidateBanner(HomeBannerEditModel draft)
    {
        if (draft == null || draft.Version != 1 || draft.GameEntryId <= 0) return "请选择已收录的游戏。";
        if (draft.PublishAt > HomeBannerSelection.LatestDefaultPublishUtc) return "预约时间超出有效范围。";
        if (string.IsNullOrWhiteSpace(draft.AltText) || draft.AltText.Length > 160 || draft.Note?.Length > 1000)
            return "请填写 160 字以内的图片说明，补充信息最多 1000 字。";
        if (draft.Image?.Length > 2048 || !UrlSafety.IsExternalHttpUrl(draft.Image) ||
            !Uri.TryCreate(draft.Image, UriKind.Absolute, out var image) || image.UserInfo.Length > 0 ||
            image.Host is not ("image.cngal.org" or "pic.cngal.top" or "res.cngal.org"))
            return "请在站内上传横幅。";
        foreach (var link in new[] { draft.ExternalUrl, draft.EvidenceUrl })
            if (!string.IsNullOrWhiteSpace(link) && (link.Length > 2048 || !UrlSafety.IsExternalHttpUrl(link)
                || !Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0))
                return "请输入有效的 HTTP 或 HTTPS 链接。";
        return null;
    }

    [HttpPost]
    public async Task<ActionResult<Result>> SubmitHomeBanner(HomeBannerEditModel draft)
    {
        var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
        if (user == null) return Unauthorized();
        if (draft?.PublishAt is DateTime publishAt) draft.PublishAt = publishAt.ToUniversalTime();
        var error = ValidateBanner(draft);
        if (error != null) return new Result { Error = error };
        if (draft.PublishAt <= DateTime.UtcNow)
            return new Result { Error = "预约时间须晚于当前时间。" };
        var game = await BannerGames.SingleOrDefaultAsync(e => e.Id == draft.GameEntryId);
        if (game == null) return new Result { Error = "游戏不存在或暂未公开。" };
        draft.Image = draft.Image.Trim();
        draft.ExternalUrl = draft.ExternalUrl?.Trim();
        draft.EvidenceUrl = draft.EvidenceUrl?.Trim();
        draft.AltText = draft.AltText.Trim();
        await _unitOfWork.RunAsync(() => _examineService.AddEditRecordAsync(game, user, draft,
            Operation.SubmitHomeBanner, draft.Note, isAdmin: false));
        return new Result { Successful = true };
    }

    private async Task<ExamineViewModel> GetBannerDetailAsync(ExamineViewModel model, Examine record)
    {
        var draft = JsonConvert.DeserializeObject<HomeBannerEditModel>(record.Context);
        var now = DateTime.UtcNow;
        var game = await FindBannerGameAsync(draft.GameEntryId);
        var versions = await _unitOfWork.Db.Carousels.AsNoTracking()
            .Where(c => c.Type == CarouselType.Home && c.GameEntryId == draft.GameEntryId).ToListAsync();
        var current = HomeBannerSelection.Current(versions, now).FirstOrDefault();
        var own = versions.FirstOrDefault(c => c.SourceExamineId == record.Id);
        model.ObjectName = game?.Name ?? "游戏词条不可用";
        model.Image = game?.Cover;
        model.ObjectId = draft.GameEntryId;
        model.Type = ExaminedNormalListModelType.HomeBanner;
        model.Banner = new BannerReview
        {
            Draft = draft, Game = game,
            PublicationStatus = own == null ? null : own.Priority < 0 || game == null ? "已下架" :
                own.PublishAt > now ? $"待上线 · {FormatBannerTime(own.PublishAt.Value)}" :
                current?.Id == own.Id ? "已上线" : "已替换"
        };
        model.ObjectBriefIntroduction = model.Banner.PublicationStatus;
        model.RawContent = record.Context;
        if (record.IsPassed == null)
        {
            var next = versions.Where(c => c.PublishAt > now && c.Priority >= 0).Min(c => c.PublishAt);
            if (model.IsAdmin && next.HasValue)
                model.ObjectBriefIntroduction = $"同一游戏的另一张横幅将于 {FormatBannerTime(next.Value)} 上线";
            if (current != null)
                model.BeforeModel = BannerPreview(current.Image, current.Note, current.Link, current.PublishAt, "历史横幅");
        }
        model.AfterModel = BannerPreview(draft.Image, draft.AltText, BannerLink(draft), draft.PublishAt);
        if (!string.IsNullOrWhiteSpace(draft.EvidenceUrl))
            model.AfterModel.Outlinks.Add(new() { DisplayName = "可玩版本", Link = draft.EvidenceUrl });
        if (model.IsAdmin && record.IsPassed == null)
            model.Banner.RecentSubmissions = await RecentGroupApplicationsAsync(record.Id, draft.GameEntryId);
        return model;
    }

    private static string BannerLink(HomeBannerEditModel draft) =>
        string.IsNullOrWhiteSpace(draft.ExternalUrl) ? $"/entries/index/{draft.GameEntryId}" : draft.ExternalUrl;

    private static string FormatBannerTime(DateTime utc) =>
        utc > HomeBannerSelection.LatestDisplayableUtc ? "时间超出有效范围" : utc.AddHours(8).ToString("yyyy-MM-dd HH:mm");

    private ExaminePreDataModel BannerPreview(string image, string altText, string link, DateTime? publishAt,
        string defaultTime = "审核通过后立即上线")
    {
        var preview = new ExaminePreDataModel();
        preview.Pictures.Add(new() { Url = _appHelper.GetImagePath(image, ""), Note = "首页横幅" });
        preview.Texts.Add(new()
        {
            Modifier = "横幅信息",
            Informations =
            [
                new() { DisplayName = "图片说明", DisplayValue = altText },
                new() { DisplayName = "上线时间", DisplayValue = publishAt.HasValue
                    ? FormatBannerTime(publishAt.Value) : defaultTime }
            ]
        });
        preview.Outlinks.Add(new() { DisplayName = "跳转目标", Link = UrlSafety.GetSafeHref(link) });
        return preview;
    }

    private async Task<List<string>> RecentGroupApplicationsAsync(long recordId, int gameId)
    {
        var recent = await _unitOfWork.Db.Examines.AsNoTracking()
            .Where(e => e.Operation == Operation.SubmitHomeBanner && e.Id < recordId)
            .OrderByDescending(e => e.Id).Take(50).Select(e => new { e.Id, e.Context, e.ApplyTime }).ToListAsync();
        var drafts = recent.Select(x => (x.Id, x.ApplyTime, Draft: JsonConvert.DeserializeObject<HomeBannerEditModel>(x.Context))).ToList();
        var ids = drafts.Select(x => x.Draft.GameEntryId).Append(gameId).Distinct().ToArray();
        var groups = await _unitOfWork.Db.EntryStaffs.AsNoTracking()
            .Where(s => s.FromEntry.HasValue && ids.Contains(s.FromEntry.Value) && s.PositionGeneral == PositionGeneralType.ProductionGroup)
            .Select(s => new { Game = s.FromEntry.Value, Group = s.ToEntry, Name = s.ToEntryNavigation.Name ?? s.Name,
                Title = s.FromEntryNavigation.Name }).ToListAsync();
        var mine = groups.Where(g => g.Game == gameId).ToArray();
        var result = new List<string>();
        foreach (var d in drafts)
        {
            var other = groups.Where(g => g.Game == d.Draft.GameEntryId).ToList();
            var matches = (from a in mine from b in other
                let exact = a.Group > 0 && a.Group == b.Group
                where exact || ((a.Group is null or 0 || b.Group is null or 0) &&
                    !string.IsNullOrWhiteSpace(a.Name) && a.Name == b.Name)
                select a.Name + (exact ? "" : "（同名待核实）")).Distinct().ToArray();
            if (matches.Length > 0)
                result.Add($"#{d.Id} · {d.ApplyTime.AddHours(8):yyyy-MM-dd} · {other[0].Title} · {string.Join("、", matches)}");
        }
        return result;
    }

    private async Task<ActionResult<ExamineProcResultModel>> ReviewBannerAsync(Models.ExaminedViewModel request)
    {
        if (!_userService.CheckCurrentUserRole("Admin")) return Forbid();
        var admin = await _appHelper.GetAPICurrentUserAsync(HttpContext);
        if (admin == null) return Unauthorized();
        var db = _unitOfWork.Db;
        var snapshot = await db.Examines.AsNoTracking().Where(e => e.Id == request.Id)
            .Select(e => e.Context).SingleAsync();
        var draft = JsonConvert.DeserializeObject<HomeBannerEditModel>(snapshot);
        static ExamineProcResultModel Fail(string message) => new() { Error = message };

        return await _unitOfWork.RunAsync(async () =>
        {
            await _unitOfWork.LockAsync<Entry>(draft.GameEntryId);
            if (request.IsPassed) await _unitOfWork.LockCarouselScheduleAsync();
            var record = await db.Examines.SingleOrDefaultAsync(e => e.Id == request.Id);
            if (record == null || record.Operation != Operation.SubmitHomeBanner || record.Context != snapshot ||
                !await _unitOfWork.TryClaimAsync(record, request.IsPassed))
                return Fail("申请已变更或已处理，请刷新。");

            var now = DateTime.UtcNow;
            var publish = draft.PublishAt > now ? draft.PublishAt.Value : now;
            if (request.IsPassed)
            {
                if (ValidateBanner(draft) is string error) return Fail(error);
                if (!await BannerGames.AnyAsync(g => g.Id == draft.GameEntryId)) return Fail("游戏词条不可用，无法通过审核。");
                if (await db.Carousels.AnyAsync(c => c.Type == CarouselType.Home &&
                    c.GameEntryId == draft.GameEntryId && c.PublishAt == publish))
                    return Fail("该游戏此时已有排期，请在轮播图管理中调整。");
                db.Carousels.Add(new Carousel
                {
                    GameEntryId = draft.GameEntryId, SourceExamineId = record.Id, Type = CarouselType.Home,
                    Image = draft.Image, Note = draft.AltText, PublishAt = publish,
                    PinStartAt = publish, PinEndAt = publish.AddDays(BannerSchedule.DefaultPinDays),
                    Link = BannerLink(draft)
                });
            }

            record.PassedTime = now;
            record.PassedAdminName = admin.UserName;
            record.Comments = request.Comments;
            db.Messages.Add(new Message
            {
                ApplicationUserId = record.ApplicationUserId, Title = request.IsPassed ? "首页横幅审核通过" : "首页横幅已驳回",
                Text = request.IsPassed
                    ? $"上线时间 {FormatBannerTime(publish)}"
                    : string.IsNullOrWhiteSpace(request.Comments) ? "修改后可重新提交。" : "可根据审核批注修改后重新提交。",
                Link = $"examine?Id={record.Id}", LinkTitle = "查看申请", PostTime = now, Rank = "系统",
                Image = "default/logo.png", Type = request.IsPassed ? MessageType.ExaminePassed : MessageType.ExamineUnPassed
            });
            return new ExamineProcResultModel { Successful = true, ApplicationUserId = record.ApplicationUserId,
                Operation = Operation.SubmitHomeBanner };
        }, result => result.Successful, retryOnDeadlock: true);
    }
}
