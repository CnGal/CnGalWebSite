using CnGalWebSite.APIServer.Application.AiContent;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.MainSite.Shared.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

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
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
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

        var service = new AiContentService(db);
        Assert.That(await service.GetEffectiveTagIdsAsync(), Does.Contain(hiddenChild.Id));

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

        db.Tags.Remove(root);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.AiTagRules.CountAsync(), Is.Zero);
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
