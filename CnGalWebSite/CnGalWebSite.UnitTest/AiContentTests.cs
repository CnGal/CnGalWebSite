using System.Net;
using System.Text;
using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Application.Search.Meilisearch;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Application.Search.Dtos;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.MainSite.Shared.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public sealed class AiContentTests
{
    [Test]
    public void DescendantResolutionIncludesRootsAndAllLevels()
    {
        var result = AiContentService.ResolveDescendants(
            [1],
            [(1, null), (2, 1), (3, 2), (4, null)]);

        Assert.That(result, Is.EquivalentTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void DescendantResolutionDeduplicatesOverlappingRoots()
    {
        var result = AiContentService.ResolveDescendants(
            [1, 2, 1],
            [(1, null), (2, 1), (3, 2)]);

        Assert.That(result, Is.EquivalentTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void DescendantResolutionTerminatesWhenHierarchyContainsCycle()
    {
        var result = AiContentService.ResolveDescendants(
            [1],
            [(1, 3), (2, 1), (3, 2)]);

        Assert.That(result, Is.EquivalentTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void DescendantResolutionReturnsEmptyForEmptyConfiguration()
    {
        var result = AiContentService.ResolveDescendants([], [(1, null), (2, 1)]);

        Assert.That(result, Is.Empty);
    }

    [TestCase("v1:hide", AiContentMode.Hide)]
    [TestCase("v1:mask", AiContentMode.Mask)]
    [TestCase("v1:none", AiContentMode.None)]
    [TestCase("v1:only", AiContentMode.Only)]
    public void VersionedPreferenceValuesAreAccepted(string value, AiContentMode expected)
    {
        Assert.That(AiContentPreferenceService.TryParse(value, out var mode), Is.True);
        Assert.That(mode, Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("hide")]
    [TestCase("v2:hide")]
    [TestCase("v1:unknown")]
    public void MissingOrUnknownPreferenceRequiresAnotherChoice(string? value)
    {
        Assert.That(AiContentPreferenceService.TryParse(value, out var mode), Is.False);
        Assert.That(mode, Is.EqualTo(AiContentMode.Mask));
    }

    [Test]
    public async Task DatabaseClassificationTracksHierarchyAndOnlyFiltersGames()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new AiContentCache(memory);
        var invalidation = new AiContentCacheInvalidation(cache);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection)
            .AddInterceptors(invalidation, invalidation.CreateCommitInterceptor()).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var root = CreateTag("AI 根标签");
        var hiddenChild = CreateTag("AI 隐藏后代", isHidden: true);
        hiddenChild.ParentCodeNavigation = root;
        var normalTag = CreateTag("普通标签");
        var aiGame = CreateEntry("AI 游戏", EntryType.Game, hiddenChild);
        var normalGame = CreateEntry("普通游戏", EntryType.Game, normalTag);
        var nonGame = CreateEntry("非游戏词条", EntryType.Role, hiddenChild);
        db.AddRange(root, hiddenChild, normalTag, aiGame, normalGame, nonGame);
        db.AiTagRules.Add(new AiTagRule { Tag = root, CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var service = new AiContentService(db, cache);
        Assert.That(await service.GetEffectiveTagIdsAsync(), Does.Contain(hiddenChild.Id));
        var cachedIds = await service.GetAiGameIdsAsync();
        Assert.That(await service.GetAiGameIdsAsync(), Is.SameAs(cachedIds));

        var classified = await service.ClassifyGamesAsync([aiGame.Id, normalGame.Id, nonGame.Id]);
        Assert.Multiple(() =>
        {
            Assert.That(classified[aiGame.Id], Is.True);
            Assert.That(classified[normalGame.Id], Is.False);
            Assert.That(classified[nonGame.Id], Is.False);
        });

        EntryInforTipViewModel[] cards =
        [
            new() { Id = aiGame.Id, Name = aiGame.Name, Type = EntryType.Game },
            new() { Id = normalGame.Id, Name = normalGame.Name, Type = EntryType.Game },
            new() { Id = nonGame.Id, Name = nonGame.Name, Type = EntryType.Role },
        ];
        var hidden = await service.ApplyToEntryCardsAsync(cards, AiContentMode.Hide);
        var only = await service.ApplyToEntryCardsAsync(cards, AiContentMode.Only);
        var masked = await service.ApplyToEntryCardsAsync(cards, AiContentMode.Mask);

        Assert.Multiple(() =>
        {
            Assert.That(hidden.Select(x => x.Id), Is.EquivalentTo(new[] { normalGame.Id, nonGame.Id }));
            Assert.That(only.Select(x => x.Id), Is.EquivalentTo(new[] { aiGame.Id, nonGame.Id }));
            Assert.That(masked.Single(x => x.Id == aiGame.Id).IsAiGenerated, Is.True);
            Assert.That(masked.Single(x => x.Id == normalGame.Id).IsAiGenerated, Is.False);
            Assert.That(masked.Single(x => x.Id == nonGame.Id).IsAiGenerated, Is.False);
        });

        hiddenChild.ParentCodeNavigation = null!;
        await db.SaveChangesAsync();
        Assert.That((await service.ClassifyGamesAsync([aiGame.Id]))[aiGame.Id], Is.False);

        var beforeCommit = await service.GetAiGameIdsAsync();
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            aiGame.Tags.Add(root);
            await db.SaveChangesAsync();
            Assert.That(await service.GetAiGameIdsAsync(), Does.Contain(aiGame.Id));
            await transaction.CommitAsync();
        }
        Assert.That(beforeCommit, Does.Not.Contain(aiGame.Id));
        Assert.That(await service.GetAiGameIdsAsync(), Does.Contain(aiGame.Id));
        var aiGameQuery = await service.QueryAiGameIdsAsync();
        var games = db.Entries.Where(entry => entry.Type == EntryType.Game);
        var onlyGames = await service.ApplyGameFilter(games, AiContentMode.Only, aiGameQuery).Select(entry => entry.Id).ToListAsync();
        Assert.That(onlyGames, Is.EquivalentTo(new[] { aiGame.Id }));

        aiGame.Tags.Remove(root);
        await db.SaveChangesAsync();
        Assert.That(await service.GetAiGameIdsAsync(), Is.Empty);

        db.Tags.Remove(root);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.AiTagRules.CountAsync(), Is.Zero);
        Assert.That(await service.GetAiGameIdsAsync(), Is.Empty);
        var withoutRules = await service.QueryAiGameIdsAsync();
        Assert.That(await service.ApplyGameFilter(games, AiContentMode.Only, withoutRules).AnyAsync(), Is.False);
        Assert.That(await service.ApplyGameFilter(games, AiContentMode.Hide, withoutRules).CountAsync(), Is.EqualTo(2));
    }

    [TestCase(AiContentMode.Hide)]
    [TestCase(AiContentMode.Only)]
    public async Task SearchRepairsLegacyIndexAndRetriesWithTheSameAiFilter(AiContentMode mode)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var tag = CreateTag("AI 标签");
        var game = CreateEntry("AI 游戏", EntryType.Game, tag);
        db.Entries.Add(game);
        db.AiTagRules.Add(new AiTagRule { Tag = tag, CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        using var memory = new MemoryCache(new MemoryCacheOptions());
        var handler = new LegacySearchIndex();
        using var http = new HttpClient(new Meilisearch.MeilisearchMessageHandler(handler))
        {
            BaseAddress = new Uri("http://search.test"),
        };
        var helper = new MeilisearchHelper(new Meilisearch.MeilisearchClient(http),
            new RepositoryBase<Entry, int>(db), null!, new RepositoryBase<Video, long>(db),
            NullLogger<MeilisearchHelper>.Instance, new RepositoryBase<Tag, int>(db),
            new RepositoryBase<Article, long>(db), new RepositoryBase<Periphery, long>(db),
            null!, new AiContentService(db, new AiContentCache(memory)));

        var result = await helper.QueryAsync(new SearchInputModel { AiMode = mode });

        Assert.That(result.TotalCount, Is.Zero);
        Assert.That(handler.Searches, Has.Count.EqualTo(2));
        Assert.That(handler.Searches[1], Is.EqualTo(handler.Searches[0])
            .And.Contain($"originalId IN [{game.Id}]"));
        Assert.That(handler.Searches[1].Contains("NOT ("), Is.EqualTo(mode == AiContentMode.Hide));
    }

    private sealed class LegacySearchIndex : HttpMessageHandler
    {
        public List<string> Searches { get; } = [];

        private bool _settingsSubmitted;
        private bool _settingsApplied;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/search"))
            {
                Searches.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
                return _settingsApplied
                    ? Json(HttpStatusCode.OK, """{"hits":[],"query":"","processingTimeMs":0,"hitsPerPage":24,"page":1,"totalPages":0,"totalHits":0}""")
                    : Json(HttpStatusCode.BadRequest, """{"message":"originalId is not filterable","code":"invalid_search_filter","type":"invalid_request"}""");
            }

            if (path.EndsWith("/filterable-attributes"))
            {
                if (request.Method == HttpMethod.Get)
                    return Json(HttpStatusCode.OK, """["type","originalType"]""");

                var attributes = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.That(attributes, Is.EqualTo("""["type","originalType","originalId"]"""));
                _settingsSubmitted = true;
                return Json(HttpStatusCode.Accepted, """{"taskUid":1,"status":"enqueued","type":"settingsUpdate","indexUid":"SearchCache"}""");
            }

            Assert.That(path, Is.EqualTo("/tasks/1"));
            Assert.That(_settingsSubmitted, Is.True);
            _settingsApplied = true;
            return Json(HttpStatusCode.OK, """{"uid":1,"status":"succeeded","type":"settingsUpdate","indexUid":"SearchCache"}""");
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private static Tag CreateTag(string name, bool isHidden = false) => new()
    {
        Name = name,
        BriefIntroduction = string.Empty,
        MainPicture = string.Empty,
        BackgroundPicture = string.Empty,
        SmallBackgroundPicture = string.Empty,
        Thumbnail = string.Empty,
        IsHidden = isHidden,
        LastEditTime = DateTime.UtcNow,
    };

    private static Entry CreateEntry(string name, EntryType type, Tag tag) => new()
    {
        Name = name,
        DisplayName = name,
        AnotherName = string.Empty,
        BriefIntroduction = string.Empty,
        MainPicture = string.Empty,
        BackgroundPicture = string.Empty,
        SmallBackgroundPicture = string.Empty,
        Thumbnail = string.Empty,
        MainPage = string.Empty,
        Type = type,
        LastEditTime = DateTime.UtcNow,
        Tags = [tag],
    };
}
