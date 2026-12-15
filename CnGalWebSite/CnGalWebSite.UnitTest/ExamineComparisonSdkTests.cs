using System.Net;
using System.Text;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.SDK.MainSite.Queries;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class ExamineComparisonSdkTests
{
    [TestCase(ExaminedNormalListModelType.Entry, "entries")]
    [TestCase(ExaminedNormalListModelType.Article, "articles")]
    [TestCase(ExaminedNormalListModelType.Tag, "tags")]
    [TestCase(ExaminedNormalListModelType.Periphery, "peripheries")]
    [TestCase(ExaminedNormalListModelType.Video, "videos")]
    public async Task EachTypeUsesItsRealHistoryEndpoint(ExaminedNormalListModelType type, string path)
    {
        var calls = new List<string>();
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((request, _) =>
        {
            calls.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(Json(HttpStatusCode.OK, """
                {"contrastId":10,"currentId":20,"contrastModel":{"name":"Historical baseline"},"currentModel":{"name":"Historical target"}}
                """));
        });
        var result = await Query(http, storage, userCache).GetEditRecordComparisonAsync(type, 10, 20);
        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.EqualTo(new[] { $"/api/{path}/GetContrastEditRecordViews/10/20" }));
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(result.Data?.ContrastId, Is.EqualTo(10));
            Assert.That(result.Data?.CurrentId, Is.EqualTo(20));
            Assert.That(result.Data?.Before.Items.Any(f => f.DisplayValue == "Historical baseline"), Is.True);
            Assert.That(result.Data?.After.Items.Any(f => f.DisplayValue == "Historical target"), Is.True);
        });
    }

    [TestCase(-1, 20)]
    [TestCase(10, 0)]
    public async Task NonPositiveIdsDoNotSendRequests(long before, long after)
    {
        var requestCount = 0;
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((_, _) =>
        {
            requestCount++;
            return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
        });
        var result = await Query(http, storage, userCache).GetEditRecordComparisonAsync(ExaminedNormalListModelType.Entry, before, after);
        Assert.Multiple(() =>
        {
            Assert.That(requestCount, Is.Zero);
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error?.Code, Is.EqualTo("EXAMINE_COMPARISON_RANGE"));
        });
    }

    [TestCase(ExaminedNormalListModelType.User)]
    [TestCase(ExaminedNormalListModelType.Comment)]
    public async Task UnsupportedTypesDoNotSendRequests(ExaminedNormalListModelType type)
    {
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((_, _) => throw new AssertionException("Unsupported type should not reach HTTP"));
        var result = await Query(http, storage, userCache).GetEditRecordComparisonAsync(type, 10, 20);
        Assert.That(result.Error?.Code, Is.EqualTo("EXAMINE_COMPARISON_TYPE"));
    }

    [TestCase(404)]
    [TestCase(500)]
    public async Task MissingOrCrossObjectVersionsAndServerFailuresAreReported(int status)
    {
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((_, _) => Task.FromResult(Json((HttpStatusCode)status, "{}")));
        var result = await Query(http, storage, userCache).GetEditRecordComparisonAsync(ExaminedNormalListModelType.Entry, 10, 20);
        Assert.That(result.Error?.StatusCode, Is.EqualTo(status));
    }

    [Test]
    public async Task VersionOrderIsValidatedByTheServer()
    {
        var calls = new List<string>();
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((request, _) =>
        {
            calls.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(Json(HttpStatusCode.OK, """
                {"contrastId":20,"currentId":10,"contrastModel":{},"currentModel":{}}
                """));
        });
        var result = await Query(http, storage, userCache).GetEditRecordComparisonAsync(ExaminedNormalListModelType.Entry, 20, 10);
        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.EqualTo(new[] { "/api/entries/GetContrastEditRecordViews/20/10" }));
            Assert.That(result.Success, Is.True, result.Error?.Message);
        });
    }

    [Test]
    public async Task ApprovedRecordComparisonUsesThePreviousApprovedVersion()
    {
        var calls = new List<string>();
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls.Add(path);
            return Task.FromResult(path.EndsWith("/GetExaminesOverview/20", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, """
                    {"objectId":1,"objectName":"测试对象","type":0,"examines":[
                      {"id":10,"passedTime":"2026-11-12T09:00:00Z"},
                      {"id":20,"passedTime":"2026-11-12T10:00:00Z"}]}
                    """)
                : Json(HttpStatusCode.OK, """
                    {"contrastId":10,"currentId":20,"contrastModel":{"name":"Historical baseline"},"currentModel":{"name":"Historical target"}}
                    """));
        });
        var result = await Query(http, storage, userCache).GetApprovedExamineComparisonAsync(20);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(calls, Is.EqualTo(new[]
            {
                "/api/examines/GetExaminesOverview/20",
                "/api/entries/GetContrastEditRecordViews/10/20"
            }));
            Assert.That(result.Data?.Before.Items.Any(item => item.DisplayValue == "Historical baseline"), Is.True);
            Assert.That(result.Data?.After.Items.Any(item => item.DisplayValue == "Historical target"), Is.True);
        });
    }

    [Test]
    public async Task FirstApprovedVersionUsesAnEmptyComparisonBaseline()
    {
        var calls = new List<string>();
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls.Add(path);
            return Task.FromResult(path.EndsWith("/GetExaminesOverview/20", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, """
                    {"objectId":1,"objectName":"测试对象","type":0,"examines":[
                      {"id":20,"passedTime":"2026-11-12T10:00:00Z"}]}
                    """)
                : Json(HttpStatusCode.OK, """
                    {"contrastId":0,"currentId":20,"contrastModel":{},"currentModel":{"name":"First version"}}
                    """));
        });
        var result = await Query(http, storage, userCache).GetApprovedExamineComparisonAsync(20);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(calls, Is.EqualTo(new[]
            {
                "/api/examines/GetExaminesOverview/20",
                "/api/entries/GetContrastEditRecordViews/0/20"
            }));
            Assert.That(result.Data?.ContrastId, Is.Zero);
            Assert.That(result.Data?.After.Items.Any(item => item.DisplayValue == "First version"), Is.True);

            var diff = RecordDiffBuilder.Build(result.Data!.Before, result.Data.After);
            Assert.That(diff.Items.Single(i => i.Item.Label == "类型").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(diff.Items.Single(i => i.Item.Label == "类型").After?.DisplayValue, Is.EqualTo("游戏"));
            Assert.That(diff.Items.Single(i => i.Item.Label == "样式模板").Change, Is.EqualTo(RecordChangeKind.Added));
        });
    }

    [TestCase(ExaminedNormalListModelType.Entry, "entries", "类型", "游戏")]
    [TestCase(ExaminedNormalListModelType.Article, "articles", "类型", "感想")]
    [TestCase(ExaminedNormalListModelType.Video, "videos", "版权", "原创")]
    [TestCase(ExaminedNormalListModelType.Periphery, "peripheries", "类型", "其他周边类型")]
    public async Task FirstApprovedVersionShowsDefaultEnumAsAddedWhileLaterComparisonHidesUnchangedEnum(
        ExaminedNormalListModelType type, string path, string enumLabel, string enumValue)
    {
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var http = Client((request, _) =>
        {
            var isFirst = request.RequestUri!.AbsolutePath.EndsWith($"/api/{path}/GetContrastEditRecordViews/0/20", StringComparison.Ordinal);
            var payload = isFirst
                ? """{"contrastId":0,"currentId":20,"contrastModel":{},"currentModel":{"name":"新对象"}}"""
                : """{"contrastId":10,"currentId":20,"contrastModel":{"name":"旧对象"},"currentModel":{"name":"新对象"}}""";
            return Task.FromResult(Json(HttpStatusCode.OK, payload));
        });

        var first = await Query(http, storage, userCache).GetEditRecordComparisonAsync(type, 0, 20);
        var later = await Query(http, storage, userCache).GetEditRecordComparisonAsync(type, 10, 20);

        Assert.Multiple(() =>
        {
            Assert.That(first.Success, Is.True, first.Error?.Message);
            var firstEnum = RecordDiffBuilder.Build(first.Data!.Before, first.Data.After).Items.Single(i => i.Item.Label == enumLabel);
            Assert.That(firstEnum.Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(firstEnum.After?.DisplayValue, Is.EqualTo(enumValue));

            Assert.That(later.Success, Is.True, later.Error?.Message);
            var laterEnum = RecordDiffBuilder.Build(later.Data!.Before, later.Data.After).Items.Single(i => i.Item.Label == enumLabel);
            Assert.That(laterEnum.Change, Is.EqualTo(RecordChangeKind.Unchanged));
        });
    }

    [Test]
    public void CancellationIsPropagated()
    {
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        using var cancellation = new CancellationTokenSource();
        using var http = Client(async (_, token) => { cancellation.Cancel(); await Task.Delay(100, token); return Json(HttpStatusCode.OK, "{}"); });
        Assert.CatchAsync<OperationCanceledException>(() => Query(http, storage, userCache)
            .GetEditRecordComparisonAsync(ExaminedNormalListModelType.Entry, 10, 20, cancellation.Token));
    }

    [Test]
    public void ImageReplacementIsReportedAsModifiedInsteadOfRemovedAndAdded()
    {
        var before = new RecordPreviewModel { Items = [
            new() { Key = "picture/old", Group = "图片", Kind = RecordPreviewKind.Image, Label = "主视觉",
                Value = "https://media.example/old.png", DisplayValue = "https://media.example/old.png", Url = "https://media.example/old.png" }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "picture/new", Group = "图片", Kind = RecordPreviewKind.Image, Label = "主视觉",
                Value = "https://media.example/new.png", DisplayValue = "https://media.example/new.png", Url = "https://media.example/new.png" }
        ] };

        var diff = RecordDiffBuilder.Build(before, after);

        Assert.Multiple(() =>
        {
            Assert.That(diff.Items, Has.Count.EqualTo(1));
            Assert.That(diff.Items[0].Change, Is.EqualTo(RecordChangeKind.Modified));
            Assert.That(diff.Items[0].Before?.Value, Is.EqualTo("https://media.example/old.png"));
            Assert.That(diff.Items[0].After?.Value, Is.EqualTo("https://media.example/new.png"));
        });
    }

    [Test]
    public void MultipleImageReplacementsArePairedAsModifiedRows()
    {
        var before = new RecordPreviewModel { Items = [
            new() { Key = "picture/old-1", Group = "图片", Kind = RecordPreviewKind.Image, Label = "旧图一",
                Value = "https://media.example/old-1.png", DisplayValue = "https://media.example/old-1.png", Url = "https://media.example/old-1.png",
                Properties = [new() { Key = "Priority", Label = "优先级", Value = "1", DisplayValue = "1" }] },
            new() { Key = "picture/old-2", Group = "图片", Kind = RecordPreviewKind.Image, Label = "旧图二",
                Value = "https://media.example/old-2.png", DisplayValue = "https://media.example/old-2.png", Url = "https://media.example/old-2.png",
                Properties = [new() { Key = "Priority", Label = "优先级", Value = "2", DisplayValue = "2" }] }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "picture/new-1", Group = "图片", Kind = RecordPreviewKind.Image, Label = "新图一",
                Value = "https://media.example/new-1.png", DisplayValue = "https://media.example/new-1.png", Url = "https://media.example/new-1.png",
                Properties = [new() { Key = "Priority", Label = "优先级", Value = "1", DisplayValue = "1" }] },
            new() { Key = "picture/new-2", Group = "图片", Kind = RecordPreviewKind.Image, Label = "新图二",
                Value = "https://media.example/new-2.png", DisplayValue = "https://media.example/new-2.png", Url = "https://media.example/new-2.png",
                Properties = [new() { Key = "Priority", Label = "优先级", Value = "2", DisplayValue = "2" }] }
        ] };

        var diff = RecordDiffBuilder.Build(before, after);

        Assert.Multiple(() =>
        {
            Assert.That(diff.Items, Has.Count.EqualTo(2));
            Assert.That(diff.Items.All(item => item.Change == RecordChangeKind.Modified), Is.True);
        });
    }

    [Test]
    public void ExplicitlyClearedFieldIsModifiedInsteadOfRemoved()
    {
        var before = new RecordPreviewModel { Items = [
            new() { Key = "main/Name", Group = "主要信息", Kind = RecordPreviewKind.Text, Label = "名称", Value = "A", DisplayValue = "A" }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "main/Name", Group = "主要信息", Kind = RecordPreviewKind.Text, Label = "名称", Value = "", DisplayValue = "" }
        ] };

        var diff = RecordDiffBuilder.Build(before, after);

        Assert.Multiple(() =>
        {
            Assert.That(diff.Items, Has.Count.EqualTo(1));
            Assert.That(diff.Items[0].Change, Is.EqualTo(RecordChangeKind.Modified));
            Assert.That(diff.Items[0].After, Is.Not.Null);
            Assert.That(diff.Items[0].After?.Value, Is.Empty);
        });
    }

    [Test]
    public void DisplayOnlyChangeIsReportedAsModified()
    {
        var before = new RecordPreviewModel { Items = [
            new() { Key = "link/官网", Group = "外链", Kind = RecordPreviewKind.Link, Label = "官网",
                Value = "https://example.com", DisplayValue = "旧链接文字", Url = "https://example.com" }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "link/官网", Group = "外链", Kind = RecordPreviewKind.Link, Label = "官网",
                Value = "https://example.com", DisplayValue = "新链接文字", Url = "https://example.com" }
        ] };

        var diff = RecordDiffBuilder.Build(before, after);

        Assert.Multiple(() =>
        {
            Assert.That(diff.Items, Has.Count.EqualTo(1));
            Assert.That(diff.Items[0].Change, Is.EqualTo(RecordChangeKind.Modified));
            Assert.That(diff.Items[0].Before?.DisplayValue, Is.EqualTo("旧链接文字"));
            Assert.That(diff.Items[0].After?.DisplayValue, Is.EqualTo("新链接文字"));
        });
    }

    [Test]
    public void ApprovedVersionsAreOrderedByPassedTimeThenId()
    {
        var laterApprovalWithLowerId = new Examine
        {
            Id = 10,
            IsPassed = true,
            PassedTime = new DateTime(2026, 11, 12, 11, 0, 0)
        };
        var earlierApprovalWithHigherId = new Examine
        {
            Id = 20,
            IsPassed = true,
            PassedTime = new DateTime(2026, 11, 12, 9, 0, 0)
        };

        var ordered = RecordVersionOrder.Approved([laterApprovalWithLowerId, earlierApprovalWithHigherId]).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(ordered.Select(r => r.Id), Is.EqualTo(new[] { 20L, 10L }));
            Assert.That(RecordVersionOrder.Compare(earlierApprovalWithHigherId, laterApprovalWithLowerId), Is.LessThan(0));
        });
    }

    [Test]
    public void ReplayStopsAtTheLastRequestedVersionNotTheHighestId()
    {
        // 基准版本先通过但 Id 更大，当前版本后通过却 Id 更小。
        var contrast = new Examine { Id = 100, IsPassed = true, PassedTime = new DateTime(2026, 11, 12, 9, 0, 0) };
        var current = new Examine { Id = 90, IsPassed = true, PassedTime = new DateTime(2026, 11, 12, 10, 0, 0) };
        var records = RecordVersionOrder.Approved([contrast, current]).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(records.Select(r => r.Id), Is.EqualTo(new[] { 100L, 90L }));
            // 停在第 1 条才能回放出当前版本；按最大 Id=100 会在第 0 条就停。
            Assert.That(RecordVersionOrder.LastRequestedPosition(records, new HashSet<long> { 100, 90 }), Is.EqualTo(1));
            Assert.That(RecordVersionOrder.LastRequestedPosition(records, new HashSet<long> { 90 }), Is.EqualTo(1));
            Assert.That(RecordVersionOrder.LastRequestedPosition(records, new HashSet<long> { 100 }), Is.EqualTo(0));
            Assert.That(RecordVersionOrder.LastRequestedPosition(records, new HashSet<long> { 0 }), Is.EqualTo(-1));
        });
    }

    [Test]
    public void DiffKeepsDuplicateRowsAndOnlyReportsChangedValues()
    {
        var before = new RecordPreviewModel { Items = [
            new() { Key = "text/1", Group = "信息", Kind = RecordPreviewKind.Text, Label = "同名字段", Value = "值一", DisplayValue = "值一" },
            new() { Key = "text/2", Group = "信息", Kind = RecordPreviewKind.Text, Label = "同名字段", Value = "值二", DisplayValue = "值二" },
            new() { Key = "stable", Group = "信息", Kind = RecordPreviewKind.Text, Label = "固定字段", Value = "相同", DisplayValue = "相同" },
            new() { Key = "property", Group = "信息", Kind = RecordPreviewKind.Text, Label = "附加字段", Value = "值", DisplayValue = "值",
                Properties = [new() { Key = "note", Label = "备注", Value = "旧", DisplayValue = "旧" }] }
        ] };
        var after = new RecordPreviewModel { Items = [
            new() { Key = "text/1", Group = "信息", Kind = RecordPreviewKind.Text, Label = "同名字段", Value = "值一", DisplayValue = "值一" },
            new() { Key = "text/2", Group = "信息", Kind = RecordPreviewKind.Text, Label = "同名字段", Value = "值二", DisplayValue = "值二" },
            new() { Key = "stable", Group = "信息", Kind = RecordPreviewKind.Text, Label = "固定字段", Value = "相同", DisplayValue = "相同" },
            new() { Key = "property", Group = "信息", Kind = RecordPreviewKind.Text, Label = "附加字段", Value = "值", DisplayValue = "值",
                Properties = [new() { Key = "note", Label = "备注", Value = "新", DisplayValue = "新" }] }
        ] };

        var diff = RecordDiffBuilder.Build(before, after);

        Assert.Multiple(() =>
        {
            Assert.That(diff.Items.Count, Is.EqualTo(4));
            Assert.That(diff.Items.Count(i => i.Changed), Is.EqualTo(1));
            Assert.That(diff.Items.Single(i => i.Changed).Item.Key, Is.EqualTo("property"));
            Assert.That(diff.Items.Where(i => !i.Changed).Select(i => i.Item.Key), Does.Contain("text/1").And.Contain("text/2"));
        });
    }
    [Test]
    public void MediaMatchesUseUniqueUrlsBeforeNamesAndIgnoreDefaultPriorities()
    {
        static RecordPreviewItem Media(string key, string label, string url, RecordPreviewKind kind = RecordPreviewKind.Image) =>
            new() { Key = key, Group = "媒体", Kind = kind, Label = label, Value = url, Url = url,
                Properties = [new() { Key = "Priority", Value = "0" }] };
        var before = new RecordPreviewModel { Items = [
            Media("a", "封面", "1"), Media("b", "宣传", "2"), Media("c", "旧", "3"),
            Media("old/0", "原名", "4", RecordPreviewKind.Audio), Media("old/1", "不变", "5", RecordPreviewKind.Audio)
        ] };
        var after = new RecordPreviewModel { Items = [
            Media("d", "封面", "2"), Media("e", "宣传", "1"), Media("f", "新", "6"),
            Media("new/0", "不变", "5", RecordPreviewKind.Audio), Media("new/1", "改名", "4", RecordPreviewKind.Audio)
        ] };
        var rows = RecordDiffBuilder.Build(before, after).Items;
        Assert.That(rows.Where(r => r.Change == RecordChangeKind.Modified).Select(r => r.After!.Url), Is.EqualTo(new[] { "1", "2", "4" }));
        Assert.That(rows.Single(r => r.Change == RecordChangeKind.Added).Item.Url, Is.EqualTo("6"));
        Assert.That(rows.Single(r => r.Change == RecordChangeKind.Removed).Item.Url, Is.EqualTo("3"));
        Assert.That(rows.Single(r => !r.Changed).Item.Url, Is.EqualTo("5"));
    }

    [Test]
    public void PicturePathsMatchAcrossProxiesAndSizesBeforeSwappedLabels()
    {
        const string original = "https://image.cngal.org/images/upload/20231108/b10db068dafcc6df54bb6a665a7070d7c7331196.png";
        const string proxy = "https://tucang.cngal.top/api/image/show/47560a67088d68778f872c64ba8ad338?";
        static RecordPreviewItem Picture(string label, string url) =>
            new() { Key = url, Kind = RecordPreviewKind.Image, Group = "图片", Label = label, Value = url, Url = url };
        var before = new RecordPreviewModel { Items = [
            Picture("封面", original), Picture("立绘", "http://pic.cngal.top/images/role.md.png?size=1"),
            Picture("", "https://example.org/common/hero-001.jpg")
        ] };
        var after = new RecordPreviewModel { Items = [
            Picture("封面", "https://image.cngal.org/images/role.png?size=2"),
            Picture("立绘", proxy + Uri.EscapeDataString(original)),
            Picture("", "https://example.org/common/hero-002.jpg")
        ] };
        var rows = RecordDiffBuilder.Build(before, after).Items;
        Assert.That(rows.Where(r => r.Change == RecordChangeKind.Modified).Select(r => r.After!.Label),
            Is.EqualTo(new[] { "立绘", "封面" }));
        Assert.That(rows.Count(r => r.Change == RecordChangeKind.Added), Is.EqualTo(1));
        Assert.That(rows.Count(r => r.Change == RecordChangeKind.Removed), Is.EqualTo(1));
    }

    private static ExamineQueryService Query(HttpClient http, MemoryCache storage, ExamineUserCache users)
        => new(http, new PublicDataCache(storage, new User()), NullLogger<ExamineQueryService>.Instance, users, new User());
    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        => new(new Handler(send)) { BaseAddress = new Uri("https://test.invalid/") };
    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token); }
    private sealed class User : ICurrentUserAccessor
    { public string? GetCurrentUserId() => null; public CurrentIdentityState GetIdentityState() => CurrentIdentityState.Anonymous; }
}
