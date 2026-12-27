using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Peripheries;
using CnGalWebSite.DataModel.ViewModel.Tags;
using CnGalWebSite.DataModel.ViewModel.Videos;

namespace CnGalWebSite.DataModel.ViewModel.Editing;

public enum EditMode { Existing = 1, ResumeCreation }

public sealed record EditSectionState(Operation Operation, EditState State, string Revision = null);

public sealed class EditFormResponse<T>
{
    public EditMode Mode { get; set; }
    public string GroupRevision { get; set; }
    public T Data { get; set; }
    public List<EditSectionState> Sections { get; set; } = [];
    public EditRecovery Recovery { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<LinkedRole> LinkedRoles { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RoleSummary> RoleSummaries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RelatedGame> RelatedGames { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed record GameReEditForm(PlayedGames.EditGameRecordModel Data, bool IsDubbing, EditRecovery Recovery);

public sealed class EditRecovery
{
    public long RecordId { get; set; }
    public long? MainRecordId { get; set; }
    public string Comments { get; set; }
    public string Note { get; set; }
    public List<Operation> Targets { get; set; } = [];
    public EditParts Parts { get; set; } = new();
}

public sealed class ResumeCreationRequest
{
    public string GroupRevision { get; set; }
    public string Note { get; set; }
    public Dictionary<Operation, string> Revisions { get; set; } = [];
    public EditParts Parts { get; set; }
}

// 不使用带默认 new() 的创建模型，缺省分区不参与写入。
public sealed class EditParts
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditMainViewModel EstablishMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditAddInforViewModel EstablishAddInfor { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditMainPageViewModel EstablishMainPage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditImagesViewModel EstablishImages { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditRelevancesViewModel EstablishRelevances { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditEntryTagViewModel EstablishTags { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditAudioViewModel EstablishAudio { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditEntryWebsiteViewModel EstablishWebsite { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditArticleMainViewModel EditArticleMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditArticleMainPageViewModel EditArticleMainPage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditArticleRelevancesViewModel EditArticleRelevanes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditVideoMainViewModel EditVideoMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditVideoMainPageViewModel EditVideoMainPage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditVideoImagesViewModel EditVideoImages { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditVideoRelevancesViewModel EditVideoRelevanes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditTagMainViewModel EditTagMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditTagChildTagsViewModel EditTagChildTags { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditTagChildEntriesViewModel EditTagChildEntries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditPeripheryMainViewModel EditPeripheryMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditPeripheryImagesViewModel EditPeripheryImages { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditPeripheryRelatedEntriesViewModel EditPeripheryRelatedEntries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EditPeripheryRelatedPeripheriesViewModel EditPeripheryRelatedPeripheries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Space.EditUserDataViewModel EditUserMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Space.EditUserMainPageViewModel UserMainPage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Favorites.EditFavoriteFolderViewModel EditFavoriteFolderMain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayedGames.EditGameRecordModel EditPlayedGameMain { get; set; }
}

public sealed record EditSection(Operation Operation, string Label, string Action, Type ModelType,
    Func<BaseEditModel, BaseEditModel> Get, Action<BaseEditModel, BaseEditModel> Set,
    Func<EditParts, BaseEditModel> Read, Action<EditParts, BaseEditModel> Write);

public sealed record EditLayout(string Domain, IReadOnlyList<EditSection> Sections)
{
    public Operation Main => Sections[0].Operation;
    public EditSection this[Operation operation] => Sections.Single(s => s.Operation == operation);

    private static EditSection Part<T, TPart>(Operation operation, string label, string action,
        Func<T, TPart> get, Action<T, TPart> set, Func<EditParts, TPart> read, Action<EditParts, TPart> write)
        where T : BaseEditModel where TPart : BaseEditModel =>
        new(operation, label, action, typeof(TPart), m => get((T)m), (m, p) => set((T)m, (TPart)p),
            p => read(p), (p, value) => write(p, (TPart)value));

    public static readonly EditLayout Entry = new("entries",
    [
        Part<EstablishEntryViewModel, EditMainViewModel>(Operation.EstablishMain, "主要信息", "EditMain",
            m => m.Main, (m, v) => m.Main = v, p => p.EstablishMain, (p, v) => p.EstablishMain = v),
        Part<EstablishEntryViewModel, EditAddInforViewModel>(Operation.EstablishAddInfor, "附加信息", "EditAddInfor",
            m => m.AddInfor, (m, v) => m.AddInfor = v, p => p.EstablishAddInfor, (p, v) => p.EstablishAddInfor = v),
        Part<EstablishEntryViewModel, EditMainPageViewModel>(Operation.EstablishMainPage, "介绍", "EditMainPage",
            m => m.MainPage, (m, v) => m.MainPage = v, p => p.EstablishMainPage, (p, v) => p.EstablishMainPage = v),
        Part<EstablishEntryViewModel, EditImagesViewModel>(Operation.EstablishImages, "相册", "EditImages",
            m => m.Images, (m, v) => m.Images = v, p => p.EstablishImages, (p, v) => p.EstablishImages = v),
        Part<EstablishEntryViewModel, EditRelevancesViewModel>(Operation.EstablishRelevances, "关联", "EditRelevances",
            m => m.Relevances, (m, v) => m.Relevances = v, p => p.EstablishRelevances, (p, v) => p.EstablishRelevances = v),
        Part<EstablishEntryViewModel, EditEntryTagViewModel>(Operation.EstablishTags, "标签", "EditTags",
            m => m.Tags, (m, v) => m.Tags = v, p => p.EstablishTags, (p, v) => p.EstablishTags = v),
        Part<EstablishEntryViewModel, EditAudioViewModel>(Operation.EstablishAudio, "音频", "EditAudio",
            m => m.Audio, (m, v) => m.Audio = v, p => p.EstablishAudio, (p, v) => p.EstablishAudio = v),
        Part<EstablishEntryViewModel, EditEntryWebsiteViewModel>(Operation.EstablishWebsite, "官网", "EditWebsite",
            m => m.Website, (m, v) => m.Website = v, p => p.EstablishWebsite, (p, v) => p.EstablishWebsite = v),
    ]);

    public static readonly EditLayout Article = new("articles",
    [
        Part<CreateArticleViewModel, EditArticleMainViewModel>(Operation.EditArticleMain, "主要信息及补充信息", "EditMain",
            m => m.Main, (m, v) => m.Main = v, p => p.EditArticleMain, (p, v) => p.EditArticleMain = v),
        Part<CreateArticleViewModel, EditArticleMainPageViewModel>(Operation.EditArticleMainPage, "正文", "EditMainPage",
            m => m.MainPage, (m, v) => m.MainPage = v, p => p.EditArticleMainPage, (p, v) => p.EditArticleMainPage = v),
        Part<CreateArticleViewModel, EditArticleRelevancesViewModel>(Operation.EditArticleRelevanes, "关联", "EditRelevances",
            m => m.Relevances, (m, v) => m.Relevances = v, p => p.EditArticleRelevanes, (p, v) => p.EditArticleRelevanes = v),
    ]);

    public static readonly EditLayout Video = new("videos",
    [
        Part<CreateVideoViewModel, EditVideoMainViewModel>(Operation.EditVideoMain, "主要信息", "EditMain",
            m => m.Main, (m, v) => m.Main = v, p => p.EditVideoMain, (p, v) => p.EditVideoMain = v),
        Part<CreateVideoViewModel, EditVideoMainPageViewModel>(Operation.EditVideoMainPage, "正文", "EditMainPage",
            m => m.MainPage, (m, v) => m.MainPage = v, p => p.EditVideoMainPage, (p, v) => p.EditVideoMainPage = v),
        Part<CreateVideoViewModel, EditVideoImagesViewModel>(Operation.EditVideoImages, "图片", "EditImages",
            m => m.Images, (m, v) => m.Images = v, p => p.EditVideoImages, (p, v) => p.EditVideoImages = v),
        Part<CreateVideoViewModel, EditVideoRelevancesViewModel>(Operation.EditVideoRelevanes, "关联", "EditRelevances",
            m => m.Relevances, (m, v) => m.Relevances = v, p => p.EditVideoRelevanes, (p, v) => p.EditVideoRelevanes = v),
    ]);

    public static readonly EditLayout Tag = new("tags",
    [
        Part<CreateTagViewModel, EditTagMainViewModel>(Operation.EditTagMain, "主要信息", "EditMain",
            m => m.Main, (m, v) => m.Main = v, p => p.EditTagMain, (p, v) => p.EditTagMain = v),
        Part<CreateTagViewModel, EditTagChildTagsViewModel>(Operation.EditTagChildTags, "子标签", "EditChildTags",
            m => m.Tags, (m, v) => m.Tags = v, p => p.EditTagChildTags, (p, v) => p.EditTagChildTags = v),
        Part<CreateTagViewModel, EditTagChildEntriesViewModel>(Operation.EditTagChildEntries, "子词条", "EditChildEntries",
            m => m.Entries, (m, v) => m.Entries = v, p => p.EditTagChildEntries, (p, v) => p.EditTagChildEntries = v),
    ]);

    public static readonly EditLayout Periphery = new("peripheries",
    [
        Part<CreatePeripheryViewModel, EditPeripheryMainViewModel>(Operation.EditPeripheryMain, "主要信息", "EditMain",
            m => m.Main, (m, v) => m.Main = v, p => p.EditPeripheryMain, (p, v) => p.EditPeripheryMain = v),
        Part<CreatePeripheryViewModel, EditPeripheryImagesViewModel>(Operation.EditPeripheryImages, "图片", "EditImages",
            m => m.Images, (m, v) => m.Images = v, p => p.EditPeripheryImages, (p, v) => p.EditPeripheryImages = v),
        Part<CreatePeripheryViewModel, EditPeripheryRelatedEntriesViewModel>(Operation.EditPeripheryRelatedEntries, "关联词条", "EditRelatedEntries",
            m => m.Entries, (m, v) => m.Entries = v, p => p.EditPeripheryRelatedEntries, (p, v) => p.EditPeripheryRelatedEntries = v),
        Part<CreatePeripheryViewModel, EditPeripheryRelatedPeripheriesViewModel>(Operation.EditPeripheryRelatedPeripheries, "关联周边", "EditRelatedPeripheries",
            m => m.Peripheries, (m, v) => m.Peripheries = v, p => p.EditPeripheryRelatedPeripheries, (p, v) => p.EditPeripheryRelatedPeripheries = v),
    ]);

    public static IReadOnlyList<EditLayout> All { get; } = [Entry, Article, Video, Tag, Periphery];
}
