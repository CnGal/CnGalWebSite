using System.Net.Http.Json;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Commands;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Queries;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class PendingEditNoticeSdkTests
{
    [Test]
    public async Task DetailsSelectOnlyTheCurrentUsersPreviewSections()
    {
        using var storage = new MemoryCache(new MemoryCacheOptions());
        var user = new User();
        var cache = new PublicDataCache(storage, user);
        using var client = CreateClient((request, _) => Task.FromResult(new HttpResponseMessage
        {
            Content = request.RequestUri!.AbsolutePath.ToLowerInvariant() switch
            {
                "/api/entries/getentryview/42" => JsonContent.Create(new { Id = 42, WebsiteState = "Preview", MainState = "Locked" }),
                "/api/articles/getarticleview/42" => JsonContent.Create(new { Id = 42, MainPageState = "Preview", MainState = "Normal" }),
                "/api/videos/getview/42" => JsonContent.Create(new { Id = 42, MainPageState = "Preview", ImagesState = "Preview" }),
                "/api/tags/gettag/42" => JsonContent.Create(new { Id = 42, ChildTagsState = "Preview", ChildEntriesState = "Locked" }),
                "/api/peripheries/getperipheryview/42" => JsonContent.Create(new { Id = 42, RelatedPeripheriesState = "Preview", RelatedEntriesState = "Normal" }),
                _ => JsonContent.Create(new { Examines = Array.Empty<object>() })
            }
        }));
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        var records = new ExamineQueryService(client, cache, NullLogger<ExamineQueryService>.Instance, userCache, user);

        var entry = await new EntryQueryService(client, cache, NullLogger<EntryQueryService>.Instance).GetEntryDetailAsync(42);
        var article = await new ArticleQueryService(client, cache, NullLogger<ArticleQueryService>.Instance).GetArticleDetailAsync(42);
        var video = await new VideoQueryService(client, cache, NullLogger<VideoQueryService>.Instance).GetVideoDetailAsync(42);
        var tag = await new TagPageQueryService(new TagQueryService(client, cache, NullLogger<TagQueryService>.Instance),
            records, user, NullLogger<TagPageQueryService>.Instance).GetAsync(42);
        var periphery = await new PeripheryQueryService(client, cache, NullLogger<PeripheryQueryService>.Instance).GetPeripheryDetailAsync(42);

        Assert.Multiple(() =>
        {
            Assert.That(entry.Data?.PendingEdits, Is.EqualTo(new[] { Operation.EstablishWebsite }), entry.Error?.Message);
            Assert.That(article.Data?.PendingEdits, Is.EqualTo(new[] { Operation.EditArticleMainPage }), article.Error?.Message);
            Assert.That(video.Data?.PendingEdits, Is.EqualTo(new[] { Operation.EditVideoImages, Operation.EditVideoMainPage }), video.Error?.Message);
            Assert.That(tag.Data?.PendingEdits, Is.EqualTo(new[] { Operation.EditTagChildTags }), tag.Error?.Message);
            Assert.That(periphery.Data?.PendingEdits, Is.EqualTo(new[] { Operation.EditPeripheryRelatedPeripheries }), periphery.Error?.Message);
        });
    }

    [TestCase(ExaminedNormalListModelType.Entry, "entries", Operation.EstablishWebsite)]
    [TestCase(ExaminedNormalListModelType.Article, "articles", Operation.None)]
    [TestCase(ExaminedNormalListModelType.Video, "videos", Operation.EditVideoImages)]
    [TestCase(ExaminedNormalListModelType.Tag, "tags", Operation.EditTagChildEntries)]
    [TestCase(ExaminedNormalListModelType.Periphery, "peripheries", Operation.EditPeripheryRelatedPeripheries)]
    public async Task RevokePreservesTheApiScope(ExaminedNormalListModelType type, string resource, Operation operation)
    {
        using var storage = new MemoryCache(new MemoryCacheOptions());
        using var userCache = new ExamineUserCache(NullLogger<ExamineUserCache>.Instance);
        var user = new User();
        string? path = null;
        HttpMethod? method = null;
        RevokeExamineModel? submitted = null;
        using var client = CreateClient(async (request, token) =>
        {
            path = request.RequestUri!.AbsolutePath;
            method = request.Method;
            submitted = await request.Content!.ReadFromJsonAsync<RevokeExamineModel>(SdkJsonSerializerOptions.Default, token);
            return new HttpResponseMessage { Content = JsonContent.Create(new { Successful = true }) };
        });
        var command = new ExamineCommandService(client, new(storage, user), NullLogger<ExamineCommandService>.Instance, userCache, user);

        var result = await command.RevokePendingEditAsync(type, 42, operation);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.Error?.Message);
            Assert.That(method, Is.EqualTo(HttpMethod.Post));
            Assert.That(path, Is.EqualTo($"/api/{resource}/RevokeExamine"));
            Assert.That(submitted?.Id, Is.EqualTo(42));
            Assert.That(submitted?.ExamineType, Is.EqualTo(operation));
        });
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new Handler(send)) { BaseAddress = new Uri($"https://{Guid.NewGuid():N}.invalid/") };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class User : ICurrentUserAccessor
    {
        public CurrentIdentityState GetIdentityState() => CurrentIdentityState.Authenticated;
        public string? GetCurrentUserId() => "test-user";
    }
}
