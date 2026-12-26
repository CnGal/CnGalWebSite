using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Search;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
namespace CnGalWebSite.DataModel.ViewModel.Admin
{
    public class ExamineViewModel
    {
        public long Id { get; set; }

        public CnGalWebSite.DataModel.ViewModel.Home.BannerReview Banner { get; set; }
        public long ObjectId { get; set; }

        /// <summary>游玩记录关联的游戏词条。ObjectId 仍为游玩记录编号。</summary>
        public int? PlayedGameEntryId { get; set; }

        public string ObjectName { get; set; }

        public string ObjectBriefIntroduction { get; set; }

        public string Image { get; set; }

        public bool IsThumbnail { get; set; }

        public ExaminedNormalListModelType Type { get; set; }

        public Operation Operation { get; set; }

        public string EditOverview { get; set; }

        /// <summary>作者提交的原始文本。只能按文本显示，不可作为 HTML 渲染；null 表示旧版响应。</summary>
        public string RawContent { get; set; }

        /// <summary>正文修改前的原始文本；null 表示只展示提交内容，空字符串表示空基准。</summary>
        public string RawBeforeContent { get; set; }

        public bool? IsPassed { get; set; }

        public string PassedAdminName { get; set; }

        public bool IsAdmin { get; set; }

        [Display(Name = "批注")]
        public string Comments { get; set; }

        public string Note { get; set; }

        public string UserId { get; set; }

        public string UserName { get; set; }

        public ExaminePreDataModel BeforeModel { get; set; } = new ExaminePreDataModel();

        public ExaminePreDataModel AfterModel { get; set; } = new ExaminePreDataModel();

        public DateTime ApplyTime { get; set; }

        public DateTime? PassedTime { get; set; }

        public long PrepositionExamineId { get; set; }

        [Display(Name = "附加贡献值")]
        public int ContributionValue { get; set; }

        public List<string> SensitiveWords { get; set; } = new List<string>() { };
    }

    public class ExaminePreDataModel
    {
        public List<PicturesAloneViewModel> Pictures { get; set; } = new List<PicturesAloneViewModel>();

        public List<SearchAloneModel> Relevances { get; set; } = new List<SearchAloneModel>();

        public List<InformationsModel> Texts { get; set; } = new List<InformationsModel>();

        public List<RelevancesKeyValueModel> Outlinks { get; set; } = new List<RelevancesKeyValueModel>();

        public List<EditAudioAloneModel> Audio { get; set; } = new List<EditAudioAloneModel>();

        public List<NewsModel> News { get; set; } = new List<NewsModel>();

        public string MainPage { get; set; }
    }
}
