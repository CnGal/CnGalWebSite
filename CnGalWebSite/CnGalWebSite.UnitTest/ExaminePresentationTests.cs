using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.Sorting;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.EditRecords;
using CnGalWebSite.DataModel.ViewModel.Home;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.DataModel.ViewModel.Space;
using CnGalWebSite.MainSite.Shared.Components.DesignSystem;
using CnGalWebSite.MainSite.Shared.Components.Features.Examine;
using CnGalWebSite.MainSite.Shared.Pages.Examine;
using CnGalWebSite.MainSite.Shared.Pages.UserCenter;
using CnGalWebSite.MainSite.Shared.Services;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

#pragma warning disable BL0006
[TestFixture]
public class ExaminePresentationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task UserCenterOnlyLoadsReviewListWithAccess(bool canReview)
    {
        var reviewListCalls = 0;
        var query = Proxy<IExamineQueryService>((method, _) => method.Name switch
        {
            nameof(IExamineQueryService.GetExamineAccessAsync) => Task.FromResult(SdkResult<bool>.Ok(canReview)),
            nameof(IExamineQueryService.GetExaminesAsync) => LoadEmptyReviewList(),
            nameof(IExamineQueryService.GetUserContentCenterAsync) => Task.FromResult(SdkResult<UserContentCenterViewModel>.Ok(new())),
            nameof(IExamineQueryService.GetUserPendingDataAsync) => Task.FromResult(SdkResult<List<UserPendingDataModel>>.Ok([])),
            _ => throw new InvalidOperationException(method.Name)
        });

        Task<SdkResult<QueryResultModel<ExamineOverviewModel, ExamineSortField>>> LoadEmptyReviewList()
        {
            reviewListCalls++;
            return Task.FromResult(SdkResult<QueryResultModel<ExamineOverviewModel, ExamineSortField>>.Ok(new()
            {
                Items = [],
                Total = 0
            }));
        }

        using var services = AuthorizedServices(query);
        await using var renderer = new TestRenderer(services);
        await renderer.Navigate("/usercenter?tab=examines");
        var root = await renderer.Mount<UserCenterPage>(new());
        var navigation = services.GetRequiredService<NavigationManager>();
        Assert.Multiple(() =>
        {
            Assert.That(renderer.AllText(root), Does.Contain("编辑记录"));
            Assert.That(renderer.AllChildren<ExamineListPanel>(root), Has.Length.EqualTo(canReview ? 1 : 0));
            Assert.That(reviewListCalls, Is.EqualTo(canReview ? 1 : 0));
            Assert.That(navigation.Uri, Does.EndWith(canReview ? "?tab=examines" : "?tab=overview"));
        });
    }

    [Test]
    public async Task UserCenterShowsEditRecordTableWithoutSearchImmediatelyAfterOverview()
    {
        var query = Proxy<IExamineQueryService>((method, _) => method.Name == nameof(IExamineQueryService.GetExamineAccessAsync)
            ? Task.FromResult(SdkResult<bool>.Ok(false))
            : throw new InvalidOperationException(method.Name));
        var spaceQuery = Proxy<ISpaceQueryService>((method, args) =>
        {
            Assert.That(method.Name, Is.EqualTo(nameof(ISpaceQueryService.GetUserEditRecordsAsync)));
            Assert.That(args!.Take(6), Is.EqualTo(new object[] { "test-user", 2, 10, ExamineSortField.PassedTime, true, ExaminedNormalListPassType.All }));
            return Task.FromResult(SdkResult<UserEditRecordsViewModel>.Ok(new()
            {
                TotalCount = 20,
                CurrentPage = 2,
                MaxCount = 10,
                Items = [new() { Id = 42, RelatedName = "my-approved-entry", IsPassed = true, PassedTime = new(2026, 11, 30) }]
            }));
        });

        using var services = AuthorizedServices(query, spaceQuery: spaceQuery);
        await using var renderer = new TestRenderer(services);
        await renderer.Navigate("/usercenter?tab=editrecords&page=2&sort=PassedTime&search=approved%20%26%20title");
        var root = await renderer.Mount<UserCenterPage>(new());
        var tabs = renderer.AllChildren<CgTabs>(root).Single();
        Assert.Multiple(() =>
        {
            Assert.That(renderer.AllText(tabs), Does.Match("概览.*编辑记录.*审阅记录"));
            Assert.That(renderer.AllText(root), Does.Contain("my-approved-entry").And.Contain("处理时间"));
            Assert.That(renderer.AllChildren<CgDataTable<ExaminedNormalListModel, ExamineSortField>>(root), Has.Length.EqualTo(1));
            Assert.That(renderer.CountAttributes(root, "type", "search"), Is.Zero);
            Assert.That(renderer.AllChildren<CgEnumSelect<ExaminedNormalListPassType>>(root), Is.Empty);
            Assert.That(renderer.CountAttributes(root, "href", "/home/editrecord?ContrastId=42&Mode=record"), Is.EqualTo(1));
            Assert.That(renderer.AllChildren<ExamineListPanel>(root), Is.Empty);
        });
    }

    [Test]
    public async Task OverviewShowsPersonalPreviewsWithoutReviewQueueAndCorrectsPreviewPage()
    {
        var previews = Enumerable.Range(1, 12).Select(id => new UserPendingDataModel
        {
            Id = id.ToString(),
            Type = ExaminedNormalListModelType.Comment,
            DisplayMode = UserPendingDataDisplayMode.Text,
            Name = "first-page-comment",
            Link = "/artices/index/42",
            BriefIntroduction = "<p>comment preview</p>"
        }).Append(new UserPendingDataModel
        {
            Id = "1",
            Type = ExaminedNormalListModelType.FavoriteFolder,
            DisplayMode = UserPendingDataDisplayMode.Main,
            Name = "second-page-folder",
            MainPicture = "/folder.png"
        }).ToList();
        var query = Proxy<IExamineQueryService>((method, _) => method.Name switch
        {
            nameof(IExamineQueryService.GetUserContentCenterAsync) => Task.FromResult(SdkResult<UserContentCenterViewModel>.Ok(new())),
            nameof(IExamineQueryService.GetUserPendingDataAsync) => Task.FromResult(SdkResult<List<UserPendingDataModel>>.Ok(previews)),
            _ => throw new InvalidOperationException(method.Name)
        });

        using var services = Services(query);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var correctedPage = 0;
        var corrected = EventCallback.Factory.Create<(int UnReviewPage, int PendingPage, int EntryPage, int PreviewPage)>(
            this, pages => { correctedPage = pages.PreviewPage; });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var firstPage = (await renderer.RenderComponentAsync<UserContentOverview>()).ToHtmlString();
            var lastPage = (await renderer.RenderComponentAsync<UserContentOverview>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(UserContentOverview.PreviewPage)] = 9,
                    [nameof(UserContentOverview.PagesCorrected)] = corrected
                }))).ToHtmlString();
            Assert.Multiple(() =>
            {
                Assert.That(firstPage, Does.Contain("first-page-comment").And.Contain("href=\"/articles/index/42\"")
                    .And.Contain("<p>comment preview</p>").And.Not.Contain("second-page-folder"));
                Assert.That(lastPage, Does.Contain("second-page-folder").And.Contain("href=\"/favoritefolders/index/1\"")
                    .And.Contain("src=\"/folder.png\"").And.Not.Contain("first-page-comment"));
                Assert.That(correctedPage, Is.EqualTo(2));
            });
        });
    }

    [Test]
    public async Task OverviewRetainsReviewQueueWhenPreviewLoadFailsAndCanRetry()
    {
        var model = new UserContentCenterViewModel();
        model.PendingExamines.Add(new ExaminedNormalListModel { RelatedName = "review-queue-item" });
        var previewCalls = 0;
        var query = Proxy<IExamineQueryService>((method, _) => method.Name switch
        {
            nameof(IExamineQueryService.GetUserContentCenterAsync) => Task.FromResult(SdkResult<UserContentCenterViewModel>.Ok(model)),
            nameof(IExamineQueryService.GetUserPendingDataAsync) => Task.FromResult(++previewCalls == 1
                ? SdkResult<List<UserPendingDataModel>>.Fail("TEST", "加载预览失败")
                : SdkResult<List<UserPendingDataModel>>.Ok([new()
                {
                    Id = "1",
                    Type = ExaminedNormalListModelType.PlayedGame,
                    DisplayMode = UserPendingDataDisplayMode.Text,
                    Name = "retried-preview"
                }])),
            _ => throw new InvalidOperationException(method.Name)
        });

        using var services = Services(query);
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<UserContentOverview>(new());
        Assert.That(renderer.AllText(root), Does.Contain("review-queue-item").And.Contain("加载预览失败"));

        var retry = renderer.Children<CgAlert>(root).Single();
        await renderer.Click(renderer.Children<CgButton>(retry).Single());
        Assert.That(renderer.AllText(root), Does.Contain("review-queue-item").And.Contain("retried-preview"));
    }

    public static IEnumerable<int> Masks => Enumerable.Range(0, 64);

    [TestCaseSource(nameof(Masks))]
    public async Task ContentCombinationsShowOnlyChangesAndKeepDuplicateItems(int mask)
    {
        var data = Content(mask);
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        foreach (var reversed in new[] { false, true })
        {
            var html = await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var root = await renderer.RenderComponentAsync<RecordContentComparison>(ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["Before"] = reversed ? data : null, ["After"] = reversed ? null : data,
                }));
                return WebUtility.HtmlDecode(root.ToHtmlString());
            });
            Assert.That(html, Does.Not.Contain("已删除"));
            if (mask == 0)
            {
                Assert.That(html, Does.Contain("版本快照不完整，无法确认是否存在变化。"));
            }
            else
            {
                Assert.That(html.Split("record-comparison__row--").Length - 1, Is.EqualTo(ItemCount(mask)));
                Assert.That(html, Does.Contain("record-comparison__row--unknown"));
                if ((mask & 2) != 0) Assert.That(html, Does.Contain("重复字段").And.Contain("第一行").And.Contain("第二行"));
            }
        }
    }

    [Test]
    public void MissingOrIncompleteSnapshotsAreUnknownInsteadOfRemovedOrAdded()
    {
        var data = Content(1);

        Assert.Multiple(() =>
        {
            Assert.That(RecordDiffBuilder.Build(data, null).Items.Select(item => item.Change),
                Is.All.EqualTo(RecordChangeKind.Unknown));
            Assert.That(RecordDiffBuilder.Build(null, data).Items.Select(item => item.Change),
                Is.All.EqualTo(RecordChangeKind.Unknown));
            Assert.That(RecordDiffBuilder.Build(data, new RecordPreviewModel { IsComplete = false }).Items.Select(item => item.Change),
                Is.All.EqualTo(RecordChangeKind.Unknown));
        });
    }

    [Test]
    public async Task CompleteEqualSnapshotsReportNoChangesWhileIncompleteOnesDoNot()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        async Task<string> Render(RecordPreviewModel before, RecordPreviewModel after) =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Before"] = before, ["After"] = after }))).ToHtmlString());

        var complete = await renderer.Dispatcher.InvokeAsync(() => Render(new(), new()));
        var incomplete = await renderer.Dispatcher.InvokeAsync(() => Render(
            new() { IsComplete = false }, new() { IsComplete = false }));

        Assert.Multiple(() =>
        {
            Assert.That(complete, Does.Contain("无变化").And.Not.Contain("版本快照不完整"));
            Assert.That(incomplete, Does.Contain("版本快照不完整").And.Not.Contain(">无变化<"));
        });
    }

    [Test]
    public async Task IncompleteSnapshotsShowWarningEvenWhenChangesAreVisible()
    {
        var before = Content(1);
        before.IsComplete = false;
        var after = Content(2);
        after.IsComplete = true;
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Before"] = before, ["After"] = after }))).ToHtmlString()));

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("版本快照不完整，无法确认是否存在变化。"));
            Assert.That(html, Does.Contain("record-comparison__row--"));
        });
    }

    [Test]
    public async Task ChangedImageNoteIsVisibleOnBothSides()
    {
        var before = new RecordPreviewModel
        {
            Items = [new()
            {
                Key = "picture", Group = "图片", Kind = RecordPreviewKind.Image, Label = "旧图片说明",
                Value = "https://media.example/picture.png", DisplayValue = "https://media.example/picture.png",
                Url = "https://media.example/picture.png",
                Properties = [new() { Key = "Note", Label = "说明", Value = "旧图片说明", DisplayValue = "旧图片说明" }]
            }]
        };
        var after = new RecordPreviewModel
        {
            Items = [new()
            {
                Key = "picture", Group = "图片", Kind = RecordPreviewKind.Image, Label = "新图片说明",
                Value = "https://media.example/picture.png", DisplayValue = "https://media.example/picture.png",
                Url = "https://media.example/picture.png",
                Properties = [new() { Key = "Note", Label = "说明", Value = "新图片说明", DisplayValue = "新图片说明" }]
            }]
        };
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Before"] = before, ["After"] = after }))).ToHtmlString()));

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("旧图片说明"));
            Assert.That(html, Does.Contain("新图片说明"));
        });
    }

    [Test]
    public void AmbiguousImageReplacementsRemainSeparate()
    {
        var before = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "picture/1", Group = "图片", Kind = RecordPreviewKind.Image, Value = "https://media.example/old-1.png", Url = "https://media.example/old-1.png" },
                new() { Key = "picture/2", Group = "图片", Kind = RecordPreviewKind.Image, Value = "https://media.example/old-2.png", Url = "https://media.example/old-2.png" }
            ]
        };
        var after = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "picture/3", Group = "图片", Kind = RecordPreviewKind.Image, Value = "https://media.example/new-1.png", Url = "https://media.example/new-1.png" },
                new() { Key = "picture/4", Group = "图片", Kind = RecordPreviewKind.Image, Value = "https://media.example/new-2.png", Url = "https://media.example/new-2.png" }
            ]
        };

        var changes = RecordDiffBuilder.Build(before, after).Items;

        Assert.Multiple(() =>
        {
            Assert.That(changes.Select(item => item.Change), Is.EqualTo(new[]
            {
                RecordChangeKind.Removed, RecordChangeKind.Removed, RecordChangeKind.Added, RecordChangeKind.Added
            }));
        });
    }

    [Test]
    public async Task MediaLinksAndStringsAreRenderedWithoutExecutableHtml()
    {
        var data = Content(63);
        data.Items.First(i => i.Kind == RecordPreviewKind.Text).DisplayValue = "<script>alert(1)</script>";
        var link = data.Items.First(i => i.Kind == RecordPreviewKind.Link);
        link.Url = "javascript:alert(1)";
        link.Value = "javascript:alert(1)";
        link.DisplayValue = "unsafe-link";
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RecordContentComparison>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Before"] = null,
                ["After"] = data,
            }))).ToHtmlString());
        Assert.That(html, Does.Contain("&lt;script&gt;").And.Not.Contain("href=\"javascript:"));
        Assert.That(html, Does.Contain("preload=\"none\"").And.Not.Contain("autoplay"));
        Assert.That(html, Does.Contain("https://media.example/picture.png").And.Contain("target=\"_blank\""));
    }
    [Test]
    public async Task TextComparisonHighlightsRemovedAndAddedParts()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var before = new RecordPreviewModel { Items = [
            new() { Key = "text/1", Group = "主要信息", Kind = RecordPreviewKind.Text, Label = "简介", Value = "旧内容", DisplayValue = "旧内容" }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "text/1", Group = "主要信息", Kind = RecordPreviewKind.Text, Label = "简介", Value = "新内容", DisplayValue = "新内容" }
        ] };

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Before"] = before, ["After"] = after }))).ToHtmlString()));

        Assert.That(html, Does.Contain("record-diff-text__change--removed").And.Contain("record-diff-text__change--added"));
    }

    [Test]
    public async Task BodyComparisonUsesInlineHtmlHighlighting()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var before = new RecordPreviewModel { Items = [
            new() { Key = "body", Group = "正文", Kind = RecordPreviewKind.Body, Label = "正文", Value = "旧内容", Html = "<p>旧内容</p>" }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "body", Group = "正文", Kind = RecordPreviewKind.Body, Label = "正文", Value = "新内容", Html = "<p>新内容</p>" }
        ] };

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Before"] = before, ["After"] = after }))).ToHtmlString()));

        Assert.That(html, Does.Contain("record-value__body-diff--before").And.Contain("record-value__body-diff--after"));
        Assert.That(html, Does.Contain("<del").And.Contain("<ins"));
    }

    [Test]
    public void AddedRelationsOnlyShareARowWhenAdjacentAndOfTheSameType()
    {
        var after = ExaminePreviewMapper.FromPreData(new()
        {
            Relevances =
            [
                new() { tag = new() { Id = 1, Name = "同名" } },
                new() { tag = new() { Id = 2, Name = "同名" } },
                new() { entry = new() { Id = 1, Name = "词条甲" } },
                new() { entry = new() { Id = 2, Name = "词条乙" } },
                new() { tag = new() { Id = 3, Name = "独立标签" } },
            ]
        });
        var rows = RecordChangeRow.Groups(RecordDiffBuilder.Build(new(), after)).Single().Rows;

        var beforeAndAfter = RecordChangeRow.Groups(RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(new() { Relevances = [new() { tag = new() { Id = 2, Name = "同名" } }] }),
            ExaminePreviewMapper.FromPreData(new() { Relevances = [new() { tag = new() { Id = 1, Name = "同名" } }] })))
            .Single().Rows;

        Assert.Multiple(() =>
        {
            Assert.That(rows.Select(row => row.Title), Is.EqualTo(new[] { "标签", "词条", "标签" }));
            Assert.That(rows.Select(row => row.ItemCount), Is.EqualTo(new[] { 2, 2, 1 }));
            Assert.That(rows.Sum(row => row.PlaceCount), Is.EqualTo(3));
            Assert.That(rows[0].AddedRelations!.Select(item => item.Url),
                Is.EqualTo(new[] { "/tags/index/1", "/tags/index/2" }));
            Assert.That(beforeAndAfter.Select(row => row.Title), Is.EqualTo(new[] { "标签", "标签" }));
            Assert.That(RecordChangeRow.Groups(RecordDiffBuilder.Build(after, new())).Single().Rows, Has.Count.EqualTo(5));
            Assert.That(RecordChangeRow.Groups(RecordDiffBuilder.Build(null, after)).Single().Rows, Has.Count.EqualTo(5));
        });
    }

    [Test]
    public async Task AddedAndRemovedItemsDoNotUseInlineDiffHighlighting()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var textItem = new RecordPreviewItem
        {
            Key = "text/1", Group = "主要信息", Kind = RecordPreviewKind.Text,
            Label = "简介", Value = "新增内容", DisplayValue = "新增内容"
        };

        var addedHtml = await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["Before"] = new RecordPreviewModel { Items = [] },
                    ["After"] = new RecordPreviewModel { Items = [textItem] }
                }))).ToHtmlString()));
        var removedHtml = await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<RecordContentComparison>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["Before"] = new RecordPreviewModel { Items = [textItem] },
                    ["After"] = new RecordPreviewModel { Items = [] }
                }))).ToHtmlString()));

        Assert.Multiple(() =>
        {
            Assert.That(addedHtml, Does.Contain("record-comparison__row--added"));
            Assert.That(addedHtml, Does.Not.Contain("record-diff-text__change--added"));
            Assert.That(removedHtml, Does.Contain("record-comparison__row--removed"));
            Assert.That(removedHtml, Does.Not.Contain("record-diff-text__change--removed"));
        });
    }

    [Test]
    public async Task LinkDestinationsAndAudioNamesAreVisibleInComparison()
    {
        var before = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "link", Group = "外链", Kind = RecordPreviewKind.Link, Label = "官网", Value = "https://old.example/path", DisplayValue = "官网", Url = "https://old.example/path" },
                new() { Key = "audio", Group = "音频", Kind = RecordPreviewKind.Audio, Label = "旧名称", Value = "https://media.example/audio.mp3", DisplayValue = "https://media.example/audio.mp3", Url = "https://media.example/audio.mp3", Properties = [new() { Key = "Name", Label = "名称", Value = "旧名称", DisplayValue = "旧名称" }] }
            ]
        };
        var after = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "link", Group = "外链", Kind = RecordPreviewKind.Link, Label = "官网", Value = "https://new.example/path", DisplayValue = "官网", Url = "https://new.example/path" },
                new() { Key = "audio", Group = "音频", Kind = RecordPreviewKind.Audio, Label = "新名称", Value = "https://media.example/audio.mp3", DisplayValue = "https://media.example/audio.mp3", Url = "https://media.example/audio.mp3", Properties = [new() { Key = "Name", Label = "名称", Value = "新名称", DisplayValue = "新名称" }] }
            ]
        };
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RecordContentComparison>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Before"] = before,
                ["After"] = after
            }))).ToHtmlString());
        var text = Regex.Replace(WebUtility.HtmlDecode(html), "<[^>]+>", string.Empty);

        Assert.That(text, Does.Contain("old.example").And.Contain("new.example").And.Contain("旧名称").And.Contain("新名称"));
    }

    [Test]
    public async Task DiffToolbarUsesCgSelectAndFiltersGroupOptions()
    {
        var before = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "text/1", Group = "基本信息", Kind = RecordPreviewKind.Text, Label = "简介", Value = "旧简介", DisplayValue = "旧简介" },
                new() { Key = "link/1", Group = "外链", Kind = RecordPreviewKind.Link, Label = "旧官网", Value = "https://old.example", DisplayValue = "旧官网", Url = "https://old.example" }
            ]
        };
        var after = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "text/1", Group = "基本信息", Kind = RecordPreviewKind.Text, Label = "简介", Value = "新简介", DisplayValue = "新简介" },
                new() { Key = "text/2", Group = "相关网站", Kind = RecordPreviewKind.Text, Label = "站点", Value = "新增站点", DisplayValue = "新增站点" },
                new() { Key = "link/2", Group = "外链", Kind = RecordPreviewKind.Link, Label = "新官网", Value = "https://new.example", DisplayValue = "新官网", Url = "https://new.example" }
            ]
        };

        using var services = Services();
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<RecordContentComparison>(new() { ["Before"] = before, ["After"] = after });
        var select = renderer.AllChildren<CgSelect>(root).Single();

        Assert.That(renderer.AllText(select), Does.Contain("全部分组"));
        await renderer.DispatchByClass(select, "cg-select__trigger", "onclick", new MouseEventArgs());
        Assert.That(renderer.AllText(select), Does.Contain("基本信息").And.Contain("相关网站").And.Contain("外链"));

        var addedFilter = renderer.AllChildren<CgButton>(root).Single(b => renderer.AllText(b).Contains("新增"));
        await renderer.Click(addedFilter);
        Assert.That(renderer.AllText(select), Does.Contain("相关网站").And.Contain("外链").And.Not.Contain("基本信息"));
    }
    [Test]
    public async Task ReviewContentDefaultsToChangeSummaryTab()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var model = Review(7);
        model.EditOverview = "<p>description-only</p>";
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ReviewContent>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = model }))).ToHtmlString());

        Assert.That(WebUtility.HtmlDecode(html), Does.Contain("变更摘要").And.Contain("原始数据"));
        Assert.That(html, Does.Contain("id=\"review-panel-summary\"").And.Contain("id=\"review-panel-raw\""));
        Assert.That(html, Does.Contain("hidden=\"until-found\"").And.Not.Contain("record-raw-data"));
        Assert.That(WebUtility.HtmlDecode(html), Does.Not.Contain("description-only"));
    }

    [Test]
    public async Task ReviewContentUsesRebuiltApprovedRecordComparison()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var model = Review(7, true);
        model.BeforeModel = model.AfterModel = LegacyBody("<p>live-current-content</p>");
        var comparison = new EditRecordComparison
        {
            ContrastId = 6,
            CurrentId = 7,
            Before = ExaminePreviewMapper.FromPreData(LegacyBody("<p>rebuilt-before</p>")),
            After = ExaminePreviewMapper.FromPreData(LegacyBody("<p>rebuilt-after</p>"))
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ReviewContent>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Model"] = model,
                ["Comparison"] = comparison
            }))).ToHtmlString());
        var text = WebUtility.HtmlDecode(html);

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain("rebuilt-").And.Contain("before").And.Contain("after"));
            Assert.That(text, Does.Not.Contain("live-current-content"));
        });
    }

    [Test]
    public async Task LinkWhoseTextIsTheUrlRendersTheUrlOnce()
    {
        var url = "https://weibo.com/u/3786888223";
        var before = new RecordPreviewModel();
        var after = new RecordPreviewModel
        {
            Items =
            [
                new() { Key = "link/微博", Group = "外链", Kind = RecordPreviewKind.Link, Label = "微博",
                    Value = url, DisplayValue = url, Url = url }
            ]
        };
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RecordContentComparison>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Before"] = before,
                ["After"] = after
            }))).ToHtmlString());
        var text = Regex.Replace(WebUtility.HtmlDecode(html), "<[^>]+>", string.Empty);

        Assert.That(Regex.Matches(text, Regex.Escape(url)).Count, Is.EqualTo(1));
    }

    [Test]
    public async Task EmptyRecordNotesDoNotRenderPlaceholder()
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RecordNotes>(ParameterView.FromDictionary(new Dictionary<string, object?>()))).ToHtmlString());

        Assert.That(WebUtility.HtmlDecode(html), Does.Not.Contain("此记录未附加原始数据"));
    }
    [TestCase(null, null, false)]
    [TestCase(null, 0L, true)]
    [TestCase(null, 2L, true)]
    [TestCase("record", 2L, false)]
    [TestCase("compare", null, true)]
    [TestCase("COMPARE", null, true)]
    public void LegacyLinksAndExplicitModeAreCompatible(string? mode, long? currentId, bool compare)
        => Assert.That(RecordPresentation.IsCompareMode(mode, currentId), Is.EqualTo(compare));

    [TestCase(true), TestCase(false)]
    public async Task HomeBannerReviewUsesStandardComparisonAndUnchangedActions(bool admin)
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var model = Review(7, null, admin, 0);
        model.Operation = Operation.SubmitHomeBanner;
        model.Type = ExaminedNormalListModelType.HomeBanner;
        model.Banner = new()
        {
            Draft = new() { GameEntryId = 42 },
            RecentSubmissions = ["#66615 · 2026-12-26 · 茸雪 · #workshop", "#66610 · 2026-12-20 · 夏日回响 · #workshop"],
            Game = new()
            {
                Releases = [
                    new() { Name = "正式版", Date = new DateTime(2016, 8, 10, 16, 0, 0, DateTimeKind.Utc) },
                    new() { Name = "试玩版 · 官网", Link = "https://example.org/demo" }
                ]
            }
        };
        model.BeforeModel = new() { Pictures = [new() { Note = "首页横幅", Url = "https://image.cngal.org/old.png" }] };
        model.AfterModel = new()
        {
            Pictures = [new() { Note = "首页横幅", Url = "https://image.cngal.org/new.png" }],
            Outlinks = [new() { DisplayName = "跳转目标", Link = "https://example.org/buy" }]
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => WebUtility.HtmlDecode(
            (await renderer.RenderComponentAsync<ExamineDetailPanel>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = model }))).ToHtmlString()));
        Assert.That(html, Does.Contain("new.png").And.Contain("old.png").And.Contain("https://example.org/buy"));
        Assert.That(html, Does.Contain("变更摘要").And.Contain("原始数据").And.Contain("data-diff-bar"));
        Assert.That(html.Contains("发行记录"), Is.EqualTo(admin));
        Assert.That(html.Contains("同组投稿"), Is.EqualTo(admin));
        foreach (var submission in model.Banner.RecentSubmissions)
            Assert.That(html.Contains(submission), Is.EqualTo(admin));
        if (admin)
        {
            var start = html.IndexOf("发行记录", StringComparison.Ordinal);
            var metadata = html[start..html.IndexOf("</dl>", start, StringComparison.Ordinal)];
            Assert.That(metadata, Does.Not.Contain("<details").And.Contain("正式版").And.Contain("2016-08-11")
                .And.Contain("试玩版 · 官网").And.Contain("https://example.org/demo"));
        }
        Assert.That(html, Does.Not.Contain("特别置顶开始").And.Not.Contain("datetime-local"));
        Assert.That(html.Contains("aria-label=\"审核操作\""), Is.EqualTo(admin));
    }

    public static IEnumerable<TestCaseData> ReviewStates =>
        from bool? passed in new bool?[] { null, true, false }
        from admin in new[] { false, true }
        from dependency in new[] { -1L, 0L, 42L }
        select new TestCaseData(passed, admin, dependency);

    [TestCaseSource(nameof(ReviewStates))]
    public async Task ReviewStateAndPermissionMatrix(bool? passed, bool admin, long dependency)
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var model = Review(7, passed, admin, dependency);
        var html = await renderer.Dispatcher.InvokeAsync(async () => WebUtility.HtmlDecode(
            (await renderer.RenderComponentAsync<ExamineDetailPanel>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = model }))).ToHtmlString()));
        Assert.That(html.Contains("aria-label=\"审核操作\""), Is.EqualTo(admin && passed is null));
        Assert.That(RecordPresentation.CanProcess(model), Is.EqualTo(admin && passed is null && dependency <= 0));
        if (admin && passed is null && dependency > 0)
        {
            Assert.Multiple(() =>
            {
                Assert.That(ButtonIsDisabled(html, "通过"), Is.True);
                Assert.That(ButtonIsDisabled(html, "驳回"), Is.True);
                Assert.That(html, Does.Contain("查看前置审核 #42"));
            });
        }
        if (passed is null) Assert.That(html, Does.Contain("提交内容").And.Contain("当前内容"));
        else Assert.That(html, Does.Contain(passed == false ? "拟提交内容" : "修改后").And.Not.Contain("编辑后"));
    }

    [Test]
    public async Task RefreshDependencyReloadsUncachedRecord()
    {
        var refreshCalls = 0;
        var refreshed = Review(7, admin: true, dependency: 0);
        var query = Proxy<IExamineQueryService>((method, _) => method.Name switch
        {
            "RefreshExamineDetailAsync" => Refresh(),
            _ => throw new InvalidOperationException(method.Name)
        });
        Task<SdkResult<ExamineViewModel>> Refresh()
        {
            refreshCalls++;
            return Task.FromResult(SdkResult<ExamineViewModel>.Ok(refreshed));
        }

        using var services = Services(query);
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<ExamineDetailPanel>(new() { ["Model"] = Review(7, admin: true, dependency: 42) });
        var metadata = renderer.Children<RecordMetadata>(root).Single();
        var refresh = renderer.Children<CgButton>(metadata).Single(button => renderer.AllText(button).Contains("刷新状态"));
        await renderer.Click(refresh);

        Assert.Multiple(() =>
        {
            Assert.That(refreshCalls, Is.EqualTo(1));
            Assert.That(renderer.AllText(root), Does.Not.Contain("请先处理前置审核").And.Contain("审核操作"));
        });
    }

    [TestCase(Operation.PubulishComment)]
    [TestCase(Operation.RequestUserCertification)]
    public async Task SingleSubmissionsAreNotRepeated(Operation operation)
    {
        using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var model = Review(7, true);
        model.Operation = operation;
        model.BeforeModel = model.AfterModel = LegacyBody("<p>unique-submission</p>");
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ReviewContent>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = model }))).ToHtmlString());
        Assert.That(html.Split("unique-submission").Length - 1, Is.EqualTo(1));
    }

    [Test]
    public void ObjectLinksUseStringUserIdsAndDoNotInventTargets()
    {
        Assert.That(RecordPresentation.ObjectUrl(ExaminedNormalListModelType.User, 0, "user/a"), Is.EqualTo("/space/index/user%2Fa"));
        Assert.That(RecordPresentation.ObjectUrl(ExaminedNormalListModelType.User, 42), Is.Null);
        Assert.That(RecordPresentation.ObjectUrl(ExaminedNormalListModelType.Comment, 42), Is.Null);
        Assert.That(RecordPresentation.ObjectUrl(ExaminedNormalListModelType.PlayedGame, 75), Is.Null);
        Assert.That(RecordPresentation.ObjectUrl(ExaminedNormalListModelType.PlayedGame, 75, playedGameEntryId: 42), Is.EqualTo("/entries/index/42"));
        Assert.That(RecordPresentation.ObjectUrl(ExaminedNormalListModelType.Entry, 0), Is.Null);
        Assert.That(RecordPresentation.SupportsHistory(ExaminedNormalListModelType.FavoriteFolder), Is.False);
        Assert.That(RecordPresentation.SupportsHistory(ExaminedNormalListModelType.Video), Is.True);
    }

    [Test]
    public async Task DoubleClickSubmitsOnceAndSuccessCompletesOnce()
    {
        var writes = 0;
        var completed = 0;
        var pending = new TaskCompletionSource<SdkResult<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = Proxy<IExamineCommandService>((_, _) => { writes++; return pending.Task; });
        using var services = Services(command: command);
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<ExamineDetailPanel>(new() { ["Model"] = Review(7),
            ["OnProcCompleted"] = EventCallback.Factory.Create(this, () => completed++) });
        var buttons = renderer.Children<CgButton>(root);
        var first = renderer.Click(buttons[0]);
        await renderer.Click(buttons[1]);
        Assert.That(writes, Is.EqualTo(1));
        pending.SetResult(SdkResult<bool>.Ok(true));
        await first;
        Assert.That(completed, Is.EqualTo(1));
    }

    [Test]
    public async Task FailedSubmissionPreservesCommentsAndDetectsAnotherReviewer()
    {
        var writes = 0;
        var latest = Review(7, true);
        latest.Comments = "其他审核员的批注";
        var command = Proxy<IExamineCommandService>((_, args) =>
        {
            writes++;
            Assert.That(args![2], Is.EqualTo("请补充出处"));
            return Task.FromResult(SdkResult<bool>.Fail("ALREADY_REVIEWED", "记录已处理"));
        });
        var query = Proxy<IExamineQueryService>((_, _) => Task.FromResult(SdkResult<ExamineViewModel>.Ok(latest)));
        using var services = Services(query, command);
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<ExamineDetailPanel>(new() { ["Model"] = Review(7) });
        await renderer.Input(renderer.Children<CgTextarea>(root).Single(), "请补充出处");
        await renderer.Click(renderer.Children<CgButton>(root)[0]);
        Assert.That(renderer.AllText(root), Does.Contain("此记录已被处理").And.Contain("其他审核员的批注"));
        Assert.That(writes, Is.EqualTo(1));
        Assert.That(renderer.AllText(root), Does.Not.Contain("审核操作"));
    }

    [Test]
    public async Task RetryKeepsTypedCommentsAndChangingRecordResetsThem()
    {
        var command = Proxy<IExamineCommandService>((_, _) => Task.FromResult(SdkResult<bool>.Fail("OFFLINE", "网络错误")));
        var query = Proxy<IExamineQueryService>((_, _) => Task.FromResult(SdkResult<ExamineViewModel>.Ok(Review(7))));
        using var services = Services(query, command);
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<ExamineDetailPanel>(new() { ["Model"] = Review(7) });
        await renderer.Input(renderer.Children<CgTextarea>(root).Single(), "保留草稿");
        await renderer.Click(renderer.Children<CgButton>(root)[0]);
        Assert.That(renderer.Attribute(renderer.Children<CgTextarea>(root).Single(), "value"), Is.EqualTo("保留草稿"));
        await renderer.Render(root, new() { ["Model"] = Review(8) });
        Assert.That(renderer.Attribute(renderer.Children<CgTextarea>(root).Single(), "value"), Is.EqualTo(""));
    }

    [Test]
    public async Task ChangingRecordDiscardsAnOldSubmissionCallback()
    {
        var pending = new TaskCompletionSource<SdkResult<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = 0;
        var command = Proxy<IExamineCommandService>((_, _) => pending.Task);
        using var services = Services(command: command);
        await using var renderer = new TestRenderer(services);
        var callback = EventCallback.Factory.Create(this, () => completed++);
        var root = await renderer.Mount<ExamineDetailPanel>(new() { ["Model"] = Review(7), ["OnProcCompleted"] = callback });
        var first = renderer.Click(renderer.Children<CgButton>(root)[0]);
        await renderer.Render(root, new() { ["Model"] = Review(8), ["OnProcCompleted"] = callback });
        pending.SetResult(SdkResult<bool>.Ok(true));
        await first;
        Assert.That(completed, Is.Zero);
        Assert.That(renderer.AllText(root), Does.Contain("记录 #8"));
    }

    [Test]
    public async Task SameVersionComparisonShowsNoticeWithoutCallingComparisonApi()
    {
        var query = Proxy<IExamineQueryService>((method, _) => method.Name switch
        {
            "GetExaminesOverviewAsync" => Task.FromResult(SdkResult<ExaminesOverviewViewModel>.Ok(new()
                { ObjectId = 1, ObjectName = "测试对象", Examines = [History(1), History(2)] })),
            "GetEditRecordComparisonAsync" => throw new AssertionException("Same-version comparison should not call the API"),
            _ => throw new InvalidOperationException(method.Name)
        });
        using var services = Services(query);
        await using var renderer = new TestRenderer(services);
        await renderer.Navigate("/home/editrecord?ContrastId=1&CurrentId=1&Mode=compare");
        var root = await renderer.Attach<EditRecordPage>();
        await renderer.Render(root, new());

        Assert.That(renderer.AllText(root), Does.Contain("两个版本相同。"));
    }

    [Test]
    public async Task RecordPageReactsToParametersAndRejectsStaleResults()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var newerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var old = new TaskCompletionSource<SdkResult<ExamineViewModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var query = Proxy<IExamineQueryService>((method, args) => method.Name switch
        {
            "GetExaminesOverviewAsync" => Task.FromResult(SdkResult<ExaminesOverviewViewModel>.Ok(new()
                { ObjectId = 1, ObjectName = "测试对象", Examines = [History(1), History(2)] })),
            "GetExamineDetailAsync" when (long)args![0]! == 1 => StartOld(),
            "GetExamineDetailAsync" => StartNew(),
            _ => throw new InvalidOperationException(method.Name)
        });
        Task<SdkResult<ExamineViewModel>> StartOld() { started.TrySetResult(); return old.Task; }
        Task<SdkResult<ExamineViewModel>> StartNew() { newerStarted.TrySetResult(); return Task.FromResult(SdkResult<ExamineViewModel>.Ok(new()
            { Id = 2, AfterModel = LegacyBody("new-content") })); }
        using var services = Services(query);
        await using var renderer = new TestRenderer(services);
        await renderer.Navigate("/home/editrecord?ContrastId=1");
        var root = await renderer.Attach<EditRecordPage>();
        var first = renderer.Render(root, new());
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = renderer.Navigate("/home/editrecord?ContrastId=2&SelectedId=2");
        await newerStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        old.SetResult(SdkResult<ExamineViewModel>.Ok(new() { Id = 1, AfterModel = LegacyBody("stale-content") }));
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(renderer.AllText(root), Does.Contain("new-content").And.Not.Contain("stale-content"));
    }

    [Test]
    public async Task LeavingRecordRouteDoesNotValidateDestinationQueryAndCancelsItsLoad()
    {
        var pending = new TaskCompletionSource<SdkResult<ExamineViewModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken contentToken = default;
        var query = Proxy<IExamineQueryService>((method, args) => method.Name switch
        {
            "GetExaminesOverviewAsync" => Task.FromResult(SdkResult<ExaminesOverviewViewModel>.Ok(new()
                { ObjectId = 1, ObjectName = "测试对象", Examines = [History(1)] })),
            "GetExamineDetailAsync" => Start((CancellationToken)args![1]!),
            _ => throw new InvalidOperationException(method.Name)
        });
        Task<SdkResult<ExamineViewModel>> Start(CancellationToken token)
        {
            contentToken = token;
            started.SetResult();
            return pending.Task;
        }
        using var services = Services(query);
        await using var renderer = new TestRenderer(services);
        await renderer.Navigate("/home/editrecord?ContrastId=1");
        var root = await renderer.Attach<EditRecordPage>();
        var load = renderer.Render(root, new());
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await renderer.Navigate("/entries/index/1");
        Assert.That(contentToken.IsCancellationRequested, Is.True);
        Assert.That(renderer.AllText(root), Does.Not.Contain("请提供有效的编辑记录 ID"));
        pending.SetResult(SdkResult<ExamineViewModel>.Ok(new() { Id = 1, AfterModel = LegacyBody("stale-content") }));
        await load.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(renderer.AllText(root), Does.Not.Contain("stale-content"));
    }

    [Test]
    public async Task PendingEditNoticeAllowsMultiSelectRevocationAndSelectAll()
    {
        var revoked = new List<Operation>();
        var command = Proxy<IExamineCommandService>((method, args) =>
        {
            Assert.That(method.Name, Is.EqualTo(nameof(IExamineCommandService.RevokePendingEditAsync)));
            revoked.Add((Operation)args![2]!);
            return Task.FromResult(SdkResult<bool>.Ok(true));
        });

        using var services = AuthorizedServices(command: command);
        var navigation = (TestNavigation)services.GetRequiredService<NavigationManager>();
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<PendingEditNotice>(new()
        {
            [nameof(PendingEditNotice.ContentType)] = ExaminedNormalListModelType.Entry,
            [nameof(PendingEditNotice.ContentId)] = 42L,
            [nameof(PendingEditNotice.PendingEdits)] = new[] { Operation.EstablishMain, Operation.EstablishAddInfor, Operation.EstablishMainPage },
            [nameof(PendingEditNotice.EditUrl)] = "/entries/edit/42"
        });

        var openBtn = renderer.AllChildren<CgButton>(root).Single(b => renderer.AllText(b).Contains("撤销编辑"));
        await renderer.Click(openBtn);

        var modal = renderer.AllChildren<CgModal>(root).Single();
        Assert.That(renderer.CountAttributes(modal, "type", "checkbox"), Is.EqualTo(3));
        Assert.That(renderer.CountAttributes(modal, "type", "radio"), Is.EqualTo(0));

        await renderer.DispatchByAttribute(modal, "value", Operation.EstablishMain.ToString(), "onchange", new ChangeEventArgs { Value = true });
        await renderer.DispatchByAttribute(modal, "value", Operation.EstablishMainPage.ToString(), "onchange", new ChangeEventArgs { Value = true });

        var confirmBtn = renderer.AllChildren<CgButton>(modal).Single(b => renderer.AllText(b).Contains("确认撤销"));
        Assert.That(renderer.AllText(confirmBtn), Does.Contain("确认撤销 (2)"));
        await renderer.Click(confirmBtn);

        Assert.Multiple(() =>
        {
            Assert.That(revoked, Is.EqualTo(new[] { Operation.EstablishMain, Operation.EstablishMainPage }));
            Assert.That(navigation.ForceLoadCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task PendingEditNoticeReportsPartialFailureAndRemovesSucceededOptions()
    {
        var command = Proxy<IExamineCommandService>((_, args) =>
        {
            var op = (Operation)args![2]!;
            return Task.FromResult(op == Operation.EstablishMain
                ? SdkResult<bool>.Ok(true)
                : SdkResult<bool>.Fail("TEST", "已被审核"));
        });

        using var services = AuthorizedServices(command: command);
        var navigation = (TestNavigation)services.GetRequiredService<NavigationManager>();
        await using var renderer = new TestRenderer(services);
        var root = await renderer.Mount<PendingEditNotice>(new()
        {
            [nameof(PendingEditNotice.ContentType)] = ExaminedNormalListModelType.Entry,
            [nameof(PendingEditNotice.ContentId)] = 42L,
            [nameof(PendingEditNotice.PendingEdits)] = new[] { Operation.EstablishMain, Operation.EstablishMainPage },
            [nameof(PendingEditNotice.EditUrl)] = "/entries/edit/42"
        });

        var openBtn = renderer.AllChildren<CgButton>(root).Single(b => renderer.AllText(b).Contains("撤销编辑"));
        await renderer.Click(openBtn);

        var modal = renderer.AllChildren<CgModal>(root).Single();
        await renderer.DispatchByClass(modal, "pending-edit-options__toggle", "onclick", new MouseEventArgs());
        var confirmBtn = renderer.AllChildren<CgButton>(modal).Single(b => renderer.AllText(b).Contains("确认撤销"));
        await renderer.Click(confirmBtn);

        Assert.Multiple(() =>
        {
            Assert.That(renderer.AllText(modal), Does.Contain("正文（已被审核）"));
            Assert.That(renderer.CountAttributes(modal, "type", "checkbox"), Is.EqualTo(1));
            Assert.That(navigation.ForceLoadCount, Is.EqualTo(0));
        });

        var closeBtn = renderer.AllChildren<CgButton>(modal).Single(b => renderer.AllText(b).Contains("保留编辑"));
        await renderer.Click(closeBtn);
        Assert.That(navigation.ForceLoadCount, Is.EqualTo(1));
    }

    public static RecordPreviewModel Content(int mask)
    {
        var items = new List<RecordPreviewItem>();
        if ((mask & 1) != 0) items.Add(new() { Key = "body", Group = "正文", Kind = RecordPreviewKind.Body, Label = "正文", Value = "<p>正文内容</p>", Html = "<p>正文内容</p>" });
        if ((mask & 2) != 0)
        {
            items.Add(new() { Key = "text/1", Group = "信息分组", Kind = RecordPreviewKind.Text, Label = "重复字段", Value = "第一行", DisplayValue = "第一行" });
            items.Add(new() { Key = "text/2", Group = "信息分组", Kind = RecordPreviewKind.Text, Label = "重复字段", Value = "第二行", DisplayValue = "第二行" });
        }
        if ((mask & 4) != 0) items.Add(new() { Key = "picture", Group = "图片", Kind = RecordPreviewKind.Image, Label = "图片说明", Value = "https://media.example/picture.png", Url = "https://media.example/picture.png" });
        if ((mask & 8) != 0) items.Add(new() { Key = "relation", Group = "关联词条", Kind = RecordPreviewKind.Relation, Label = "关联词条", Value = "entry:1", DisplayValue = "关联词条", Url = "/entries/index/1" });
        if ((mask & 16) != 0) items.Add(new() { Key = "link", Group = "外链", Kind = RecordPreviewKind.Link, Label = "官网", Value = "https://example.com", Url = "https://example.com", DisplayValue = "官方网站" });
        if ((mask & 32) != 0) items.Add(new() { Key = "audio", Group = "音频", Kind = RecordPreviewKind.Audio, Label = "主题曲", Value = "https://media.example/audio.mp3", Url = "https://media.example/audio.mp3" });
        return new() { Items = items };
    }

    private static int ItemCount(int mask)
    {
        var count = 0;
        if ((mask & 1) != 0) count++;
        if ((mask & 2) != 0) count += 2;
        if ((mask & 4) != 0) count++;
        if ((mask & 8) != 0) count++;
        if ((mask & 16) != 0) count++;
        if ((mask & 32) != 0) count++;
        return count;
    }

    private static bool ButtonIsDisabled(string html, string label) =>
        Regex.Matches(html, @"<button\b[^>]*>.*?</button>", RegexOptions.Singleline)
            .Cast<Match>()
            .Any(button => Regex.IsMatch(button.Value, @"<button\b[^>]*(?<![\w-])disabled(?=[\s=>])", RegexOptions.Singleline)
                && button.Value.Contains(label, StringComparison.Ordinal));

    private static CnGalWebSite.DataModel.ViewModel.Admin.ExaminePreDataModel LegacyBody(string text) => new()
    {
        MainPage = text
    };

    private static ExamineViewModel Review(long id, bool? passed = null, bool admin = true, long dependency = 0)
        => new() { Id = id, ObjectId = 1, ObjectName = "测试对象", UserId = "test-user", UserName = "编辑者", ApplyTime = new(2026, 11, 12),
            IsAdmin = admin, IsPassed = passed, PrepositionExamineId = dependency, Operation = Operation.EstablishMain,
            BeforeModel = LegacyBody("<p>旧内容</p>"), AfterModel = LegacyBody("<p>新内容</p>") };

    private static EditRecordAloneViewModel History(long id) => new() { Id = id, UserName = "编辑者", Operation = Operation.EstablishMain };
    private static ServiceProvider Services(IExamineQueryService? query = null, IExamineCommandService? command = null)
        => new ServiceCollection().AddLogging().AddSupplyValueFromQueryProvider().AddSingleton(query ?? Proxy<IExamineQueryService>((_, _) => throw new NotSupportedException()))
            .AddSingleton(Proxy<ICurrentUserAccessor>((_, _) => ValueTask.FromResult<string?>("test-user")))
            .AddSingleton(command ?? Proxy<IExamineCommandService>((_, _) => throw new NotSupportedException()))
            .AddSingleton<ICgToastService, CgToastService>().AddSingleton<NavigationManager, TestNavigation>()
            .AddSingleton<IJSRuntime, RecordingJsRuntime>().BuildServiceProvider();
    private static ServiceProvider AuthorizedServices(IExamineQueryService? query = null, IExamineCommandService? command = null, ISpaceQueryService? spaceQuery = null)
        => new ServiceCollection().AddLogging().AddAuthorizationCore().AddCascadingAuthenticationState().AddSupplyValueFromQueryProvider()
            .AddSingleton<AuthenticationStateProvider, TestAuthStateProvider>()
            .AddSingleton(Proxy<IMainSiteAuthRequestService>((_, _) => "/account/login"))
            .AddSingleton(query ?? Proxy<IExamineQueryService>((_, _) => throw new NotSupportedException()))
            .AddSingleton(Proxy<ICurrentUserAccessor>((_, _) => ValueTask.FromResult<string?>("test-user")))
            .AddSingleton(command ?? Proxy<IExamineCommandService>((_, _) => throw new NotSupportedException()))
            .AddSingleton(spaceQuery ?? Proxy<ISpaceQueryService>((_, _) => throw new NotSupportedException()))
            .AddSingleton<ICgToastService, CgToastService>().AddSingleton<NavigationManager, TestNavigation>()
            .AddSingleton<IJSRuntime, RecordingJsRuntime>().BuildServiceProvider();
    private sealed class TestAuthStateProvider : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "tester"), new Claim("sub", "test-user")], "test"))));
    }
    private static T Proxy<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
    {
        var value = DispatchProxy.Create<T, ServiceProxy>();
        ((ServiceProxy)(object)value).Handler = handler;
        return value;
    }
    public class ServiceProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler = default!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Handler(method!, args);
    }
    private sealed class TestNavigation : NavigationManager
    {
        public int ForceLoadCount { get; private set; }
        public TestNavigation() => Initialize("https://test.example/", "https://test.example/home/editrecord");
        protected override void NavigateToCore(string uri, bool forceLoad)
        {
            if (forceLoad) ForceLoadCount++;
            Uri = ToAbsoluteUri(uri).ToString();
            NotifyLocationChanged(false);
        }
        protected override void NavigateToCore(string uri, NavigationOptions options)
            => NavigateToCore(uri, options.ForceLoad);
    }
    private sealed class TestRenderer(IServiceProvider services) : Renderer(services, services.GetRequiredService<ILoggerFactory>())
    {
        private readonly NavigationManager _navigation = services.GetRequiredService<NavigationManager>();
        protected override RendererInfo RendererInfo { get; } = new("Test", isInteractive: true);
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        protected override IComponent ResolveComponentForRenderMode(Type type, int? parent, IComponentActivator activator, IComponentRenderMode mode) => activator.CreateInstance(type);
        protected override Task UpdateDisplayAsync(in RenderBatch batch) => Task.CompletedTask;
        protected override void HandleException(Exception ex) => throw new InvalidOperationException("Render failed", ex);
        private RenderTreeFrame[] Frames(int id) { var frames = GetCurrentRenderTreeFrames(id); return frames.Array.Take(frames.Count).ToArray(); }
        public Task<int> Attach<T>() where T : IComponent => Dispatcher.InvokeAsync(() => AssignRootComponentId(InstantiateComponent(typeof(T))));
        public Task Navigate(string uri) => Dispatcher.InvokeAsync(() => _navigation.NavigateTo(uri));
        public Task Render(int id, Dictionary<string, object?> values) => Dispatcher.InvokeAsync(() => RenderRootComponentAsync(id, ParameterView.FromDictionary(values)));
        public async Task<int> Mount<T>(Dictionary<string, object?> values) where T : IComponent { var id = await Attach<T>(); await Render(id, values); return id; }
        public int[] Children<T>(int id) => Frames(id).Where(f => f.FrameType == RenderTreeFrameType.Component && f.ComponentType == typeof(T)).Select(f => f.ComponentId).ToArray();
        public int[] AllChildren<T>(int id)
        {
            var result = new List<int>();
            foreach (var f in Frames(id))
            {
                if (f.FrameType != RenderTreeFrameType.Component) continue;
                if (f.ComponentType == typeof(T)) result.Add(f.ComponentId);
                result.AddRange(AllChildren<T>(f.ComponentId));
            }
            return result.ToArray();
        }
        public int CountAttributes(int id, string name, string value)
        {
            var count = 0;
            foreach (var f in Frames(id))
            {
                if (f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name && f.AttributeValue?.ToString() == value) count++;
                else if (f.FrameType == RenderTreeFrameType.Component) count += CountAttributes(f.ComponentId, name, value);
            }
            return count;
        }
        public Task DispatchByAttribute(int id, string attrName, string attrValue, string eventName, EventArgs args)
        {
            var handlerId = FindEventHandler(id, attrName, attrValue, eventName)
                ?? throw new InvalidOperationException($"Event '{eventName}' not found for {attrName}='{attrValue}'.");
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handlerId, null, args));
        }
        public Task DispatchByClass(int id, string className, string eventName, EventArgs args)
            => DispatchByAttribute(id, "class", className, eventName, args);
        private ulong? FindEventHandler(int id, string attrName, string attrValue, string eventName)
        {
            var frames = Frames(id);
            for (var i = 0; i < frames.Length; i++)
            {
                if (frames[i].FrameType == RenderTreeFrameType.Component)
                {
                    var nested = FindEventHandler(frames[i].ComponentId, attrName, attrValue, eventName);
                    if (nested is not null) return nested;
                }
                if (frames[i].FrameType != RenderTreeFrameType.Element) continue;
                var end = i + frames[i].ElementSubtreeLength;
                var matched = false;
                ulong? handler = null;
                for (var j = i + 1; j < end && frames[j].FrameType == RenderTreeFrameType.Attribute; j++)
                {
                    if (frames[j].AttributeName == attrName && (frames[j].AttributeValue?.ToString()?.Contains(attrValue, StringComparison.Ordinal) ?? false))
                        matched = true;
                    if (frames[j].AttributeName == eventName)
                        handler = frames[j].AttributeEventHandlerId;
                }
                if (matched && handler is not null) return handler;
            }
            return null;
        }
        public object? Attribute(int id, string name) => Frames(id).FirstOrDefault(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name).AttributeValue;
        public string AllText(int id) => string.Join("", Frames(id).Select(f => f.FrameType switch
            { RenderTreeFrameType.Text => f.TextContent, RenderTreeFrameType.Markup => f.MarkupContent,
              RenderTreeFrameType.Component => AllText(f.ComponentId), _ => "" }));
        public Task Click(int id) => Event(id, "onclick", new MouseEventArgs());
        public Task Input(int id, string text) => Event(id, "oncginputcommit", new ChangeEventArgs { Value = text });
        private Task Event(int id, string name, EventArgs args) => Dispatcher.InvokeAsync(() => DispatchEventAsync(
            Frames(id).Single(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name).AttributeEventHandlerId, null, args));
    }
}
#pragma warning restore BL0006

