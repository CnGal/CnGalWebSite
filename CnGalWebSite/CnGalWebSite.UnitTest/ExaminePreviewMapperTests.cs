using CnGalWebSite.Core.Models;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Entries;
using CnGalWebSite.DataModel.ViewModel.Peripheries;
using CnGalWebSite.DataModel.ViewModel.Search;
using CnGalWebSite.DataModel.ViewModel.Videos;
using CnGalWebSite.SDK.MainSite.Models;
using CnGalWebSite.Extensions;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class ExaminePreviewMapperTests
{
    [Test]
    public void LegacyPreviewPayloadIsMappedToClientRecordItems()
    {
        var legacy = new ExaminePreDataModel
        {
            MainPage = "<p>正文</p>",
            Pictures = [new() { Note = "主图", Url = "https://example.com/a.png", Priority = 10 }],
            Texts =
            [
                new()
                {
                    Modifier = "主要信息",
                    Informations =
                    [
                        new() { DisplayName = "名称", DisplayValue = "测试词条" },
                        new() { DisplayName = "类型", DisplayValue = "游戏" }
                    ]
                }
            ],
            Relevances =
            [
                new() { entry = new EntryInforTipViewModel { Id = 42, Name = "关联词条" } }
            ],
            Outlinks = [new() { DisplayName = "官网", DisplayValue = "官网说明", Link = "https://example.com" }],
            Audio = [new() { Name = "主题曲", Url = "https://example.com/theme.mp3", BriefIntroduction = "音频说明",
                Duration = TimeSpan.FromMinutes(3), Priority = 2 }]
        };

        var result = ExaminePreviewMapper.FromPreData(legacy);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Items.Single(i => i.Kind == RecordPreviewKind.Body).Value, Is.EqualTo("<p>正文</p>"));
            Assert.That(result.Items.Single(i => i.Kind == RecordPreviewKind.Image).Url, Is.EqualTo("https://example.com/a.png"));
            Assert.That(result.Items.Where(i => i.Kind == RecordPreviewKind.Text).Select(i => i.DisplayValue),
                Is.EquivalentTo(new[] { "测试词条", "游戏" }));
            Assert.That(result.Items.Single(i => i.Kind == RecordPreviewKind.Relation).Value, Is.EqualTo("entry:42"));
            Assert.That(result.Items.Single(i => i.Kind == RecordPreviewKind.Link).Url, Is.EqualTo("https://example.com"));
            Assert.That(result.Items.Single(i => i.Kind == RecordPreviewKind.Audio).Url, Is.EqualTo("https://example.com/theme.mp3"));
            var audioProperties = result.Items.Single(i => i.Kind == RecordPreviewKind.Audio).Properties
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            Assert.That(audioProperties["Duration"], Is.EqualTo(TimeSpan.FromMinutes(3).ToString()));
            Assert.That(audioProperties["Priority"], Is.EqualTo("2"));
        });
    }

    [TestCase("主图", "app.png")]
    [TestCase("缩略图", "user.png")]
    public void LegacyDisplayPlaceholdersAreEmptyOnEitherSideOfAnImageChange(string label, string file)
    {
        RecordPreviewModel Map(string url) => ExaminePreviewMapper.FromPreData(new ExaminePreDataModel
        {
            Pictures = [new() { Note = label, Url = url }]
        });

        var placeholder = Map($"https://res.cngal.org/_content/CnGalWebSite.Shared/images/default/{file}?v=1");
        var first = Map($"https://image.cngal.org/images/upload/{file}");
        var next = Map($"https://example.com/_content/CnGalWebSite.Shared/images/default/{file}");
        var added = RecordDiffBuilder.Build(placeholder, first).Items.Single();
        var removed = RecordDiffBuilder.Build(first, placeholder).Items.Single();

        Assert.Multiple(() =>
        {
            Assert.That(added.Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(added.Before, Is.Null);
            Assert.That(removed.Change, Is.EqualTo(RecordChangeKind.Removed));
            Assert.That(removed.After, Is.Null);
            Assert.That(RecordDiffBuilder.Build(placeholder, placeholder).Items, Is.Empty);
            Assert.That(RecordDiffBuilder.Build(first, next).Items.Single().Change, Is.EqualTo(RecordChangeKind.Modified));
        });
    }

    [Test]
    public void ArticleNewsFieldsParticipateInTheSnapshot()
    {
        var legacy = RecordContentMapper.Map(new ArticleViewModel
        {
            Name = "动态标题",
            MainPage = "<p>正文</p>",
            NewsType = "公告",
            RealNewsTime = new DateTime(2026, 11, 12, 9, 30, 0),
            PubishTime = new DateTime(2026, 11, 11, 8, 0, 0),
            IsCreatedByCurrentUser = true
        });

        var values = legacy.Texts.SelectMany(t => t.Informations)
            .ToDictionary(i => i.DisplayName, i => i.DisplayValue, StringComparer.Ordinal);
        Assert.Multiple(() =>
        {
            Assert.That(values["动态类型"], Is.EqualTo("公告"));
            Assert.That(values["真实动态时间"], Is.EqualTo("2026-11-12 09:30"));
            Assert.That(values["用户创作"], Is.EqualTo("是"));
        });
    }

    [Test]
    public void VideoAuthorshipParticipatesInTheSnapshot()
    {
        var legacy = RecordContentMapper.Map(new VideoViewModel
        {
            Name = "视频",
            MainPage = "<p>正文</p>",
            IsCreatedByCurrentUser = true
        });

        var values = legacy.Texts.SelectMany(t => t.Informations)
            .ToDictionary(i => i.DisplayName, i => i.DisplayValue, StringComparer.Ordinal);
        Assert.That(values["本人创作"], Is.EqualTo("是"));
    }

    [Test]
    public void DomainHistoryViewModelIsMappedThroughTheLegacyProjection()
    {
        var legacy = RecordContentMapper.Map(new EntryIndexViewModel
        {
            Name = "历史词条",
            MainPage = "<p>历史正文</p>",
            MainPicture = "main.png",
            Tags = [new() { Id = 3, Name = "历史标签" }]
        });

        var result = ExaminePreviewMapper.FromPreData(legacy);

        Assert.Multiple(() =>
        {
            Assert.That(result.Items.Any(i => i.Kind == RecordPreviewKind.Body && i.Value == "<p>历史正文</p>"), Is.True);
            Assert.That(result.Items.Any(i => i.Kind == RecordPreviewKind.Image && i.Value == "main.png"), Is.True);
            Assert.That(result.Items.Any(i => i.Kind == RecordPreviewKind.Relation && i.Value == "tag:3"), Is.True);
        });
    }

    [Test]
    public void EntryNewsAndFullInformationParticipateInComparison()
    {
        var before = RecordContentMapper.Map(new EntryIndexViewModel
        {
            Name = "高考恋爱一百天",
            NewsOfEntry =
            [
                new() { ArticleId = 1155, Title = "要上考场的同学们", Link = "https://weibo.com/old", HappenedTime = new(2022, 6, 6) }
            ],
            AllInformation =
            [
                // 验证历史审核记录中已废弃的 Modifier 仍可按原样参与差异对比
#pragma warning disable CS0618
                new() { Modifier = "基本信息", DisplayName = "发行时间", DisplayValue = "2014年7月20日" }
#pragma warning restore CS0618
            ]
        });
        var after = RecordContentMapper.Map(new EntryIndexViewModel
        {
            Name = "高考恋爱一百天",
            NewsOfEntry =
            [
                new() { ArticleId = 2613, Title = "这游戏做了8年", Link = "https://www.bilibili.com/video/new", HappenedTime = new(2023, 5, 25) },
                new() { ArticleId = 1155, Title = "要上考场的同学们", Link = "https://weibo.com/old", HappenedTime = new(2022, 6, 6) }
            ]
        });

        var diff = RecordDiffBuilder.Build(ExaminePreviewMapper.FromPreData(before), ExaminePreviewMapper.FromPreData(after));

        Assert.Multiple(() =>
        {
            Assert.That(diff.Items.Any(item => item.Item.Group == "关联动态" && item.Item.Label == "这游戏做了8年"), Is.True);
            Assert.That(diff.Items.Any(item => item.Item.Group == "基本信息" && item.Item.Label == "发行时间" && item.Change == RecordChangeKind.Removed), Is.True);
        });
    }

    [Test]
    public void EmptyStaffModifierDoesNotLeaveTrailingSeparator()
    {
        var legacy = RecordContentMapper.Map(new EntryIndexViewModel
        {
            Name = "测试词条",
            Staffs =
            [
                new()
                {
                    Modifier = "",
                    StaffList =
                    [
                        new() { Modifier = "剧本", Names = [new() { DisplayName = "测试 Staff" }] }
                    ]
                }
            ]
        });

        Assert.That(legacy.Texts.Any(text => text.Modifier == "Staff"), Is.True);
        Assert.That(legacy.Texts.Any(text => text.Modifier.StartsWith("Staff ·", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void DuplicateTextGroupModifiersProduceDistinctKeys()
    {
        var legacy = new ExaminePreDataModel
        {
            Texts =
            [
                new()
                {
                    Modifier = "发行信息 · 同一名称",
                    Informations = [new() { DisplayName = "发行平台", DisplayValue = "Steam" }]
                },
                new()
                {
                    Modifier = "发行信息 · 同一名称",
                    Informations = [new() { DisplayName = "发行平台", DisplayValue = "百度贴吧" }]
                }
            ]
        };

        var result = ExaminePreviewMapper.FromPreData(legacy);

        Assert.Multiple(() =>
        {
            Assert.That(result.Items, Has.Count.EqualTo(2));
            Assert.That(result.Items.Select(item => item.Key).Distinct().Count(), Is.EqualTo(2));
        });
    }

    [Test]
    public void ReleasesWithSameNameAreSeparatedByPlatform()
    {
        var legacy = RecordContentMapper.Map(new EntryIndexViewModel
        {
            Name = "关于我被小学女生绑架这件事",
            Releases =
            [
                new()
                {
                    Name = "关于我被小学女生绑架这件事",
                    PublishPlatformType = PublishPlatformType.Steam,
                    Type = GameReleaseType.Official,
                    GamePlatformTypes = [GamePlatformType.Windows],
                    Time = new DateTime(2018, 5, 31),
                    Engine = "Ren'Py",
                    Link = "862690"
                },
                new()
                {
                    Name = "关于我被小学女生绑架这件事",
                    PublishPlatformType = PublishPlatformType.Other,
                    PublishPlatformName = "百度贴吧",
                    Type = GameReleaseType.Official,
                    GamePlatformTypes = [GamePlatformType.Windows],
                    Time = new DateTime(2017, 5, 31),
                    Engine = "Unity(Utage)",
                    Link = "https://tieba.baidu.com/p/5142940840"
                }
            ]
        });

        var result = ExaminePreviewMapper.FromPreData(legacy);
        var groups = result.Items
            .Where(item => item.Group.StartsWith("发行信息", StringComparison.Ordinal))
            .Select(item => item.Group)
            .Distinct()
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(groups, Has.Count.EqualTo(2));
            Assert.That(groups.Any(group => group.Contains("Steam", StringComparison.Ordinal)), Is.True);
            Assert.That(groups.Any(group => group.Contains("百度贴吧", StringComparison.Ordinal)), Is.True);
        });
    }

    [Test]
    public void InsertingARepeatedFieldDoesNotChangeEveryFollowingOccurrence()
    {
        static RecordPreviewModel Map(params string[] values)
        {
            var legacy = new ExaminePreDataModel { Texts = [new() { Modifier = "发行信息", Informations = [] }] };
            foreach (var value in values)
                legacy.Texts[0].Informations.Add(new() { DisplayName = "平台", DisplayValue = value });
            return ExaminePreviewMapper.FromPreData(legacy);
        }

        var diff = RecordDiffBuilder.Build(Map("甲", "乙"), Map("丙", "甲", "乙"));
        Assert.That(diff.Items.Single(i => i.Changed).After?.Value, Is.EqualTo("丙"));
        Assert.That(diff.Items.Single(i => i.Changed).Change, Is.EqualTo(RecordChangeKind.Added));
        var cleared = RecordDiffBuilder.Build(Map("甲", "乙"), Map("甲", ""));
        Assert.That(cleared.Items.Single(i => i.Changed).Change, Is.EqualTo(RecordChangeKind.Modified));
        Assert.That(cleared.Items.Single(i => i.Changed).After?.Value, Is.Empty);
    }

    [Test]
    public void NullLegacySnapshotIsMarkedIncomplete()
    {
        Assert.That(ExaminePreviewMapper.FromPreData(null).IsComplete, Is.False);
    }

    [Test]
    public void EmptyBaselineReportsDefaultAndNonDefaultEnumsAsAddedWithoutDefaultNoise()
    {
        var entryBefore = ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(
            new EntryIndexViewModel { IsDubbing = true }, isEmptyBaseline: true));
        var gameAfter = ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(
            new EntryIndexViewModel { Name = "测试游戏", Type = EntryType.Game, Template = EntryStyleTemplate.None, IsDubbing = true }));
        var roleAfter = ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(
            new EntryIndexViewModel { Name = "测试角色", Type = EntryType.Role, Template = EntryStyleTemplate.None, IsDubbing = true }));

        var gameDiff = RecordDiffBuilder.Build(entryBefore, gameAfter);
        var roleDiff = RecordDiffBuilder.Build(entryBefore, roleAfter);

        var articleDiff = RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new ArticleViewModel(), isEmptyBaseline: true)),
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new ArticleViewModel
            {
                Name = "新感想", Type = ArticleType.Tought, PubishTime = new DateTime(2026, 12, 15, 10, 0, 0)
            })));

        var videoDiff = RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new VideoViewModel(), isEmptyBaseline: true)),
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new VideoViewModel
            {
                Name = "新视频", Copyright = CopyrightType.Original, Duration = TimeSpan.FromMinutes(3),
                PubishTime = new DateTime(2026, 12, 15, 10, 0, 0)
            })));

        var peripheryDiff = RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new PeripheryViewModel(), isEmptyBaseline: true)),
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new PeripheryViewModel
            {
                Name = "新周边", Type = PeripheryType.None
            })));

        var editDiff = RecordDiffBuilder.Build(
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new EntryIndexViewModel
            {
                Name = "测试游戏", BriefIntroduction = "旧简介", Type = EntryType.Game, Template = EntryStyleTemplate.None
            })),
            ExaminePreviewMapper.FromPreData(RecordContentMapper.Map(new EntryIndexViewModel
            {
                Name = "测试游戏", BriefIntroduction = "新简介", Type = EntryType.Game, Template = EntryStyleTemplate.None
            })));

        Assert.Multiple(() =>
        {
            Assert.That(gameDiff.Items.Single(i => i.Item.Label == "类型").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(gameDiff.Items.Single(i => i.Item.Label == "类型").After?.DisplayValue, Is.EqualTo("游戏"));
            Assert.That(gameDiff.Items.Single(i => i.Item.Label == "样式模板").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(gameDiff.Items.Single(i => i.Item.Label == "样式模板").After?.DisplayValue, Is.EqualTo("缺省"));
            Assert.That(gameDiff.Items.Single(i => i.Item.Label == "配音").Changed, Is.False);

            Assert.That(roleDiff.Items.Single(i => i.Item.Label == "类型").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(roleDiff.Items.Single(i => i.Item.Label == "类型").After?.DisplayValue, Is.EqualTo("角色"));

            Assert.That(articleDiff.Items.Single(i => i.Item.Label == "类型").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(articleDiff.Items.Single(i => i.Item.Label == "类型").After?.DisplayValue, Is.EqualTo("感想"));
            Assert.That(articleDiff.Items.Single(i => i.Item.Label == "发布时间").Change, Is.EqualTo(RecordChangeKind.Added));

            Assert.That(videoDiff.Items.Single(i => i.Item.Label == "版权").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(videoDiff.Items.Single(i => i.Item.Label == "版权").After?.DisplayValue, Is.EqualTo("原创"));
            Assert.That(videoDiff.Items.Single(i => i.Item.Label == "时长").Change, Is.EqualTo(RecordChangeKind.Added));

            Assert.That(peripheryDiff.Items.Single(i => i.Item.Label == "类型").Change, Is.EqualTo(RecordChangeKind.Added));
            Assert.That(peripheryDiff.Items.Single(i => i.Item.Label == "类型").After?.DisplayValue, Is.EqualTo("其他周边类型"));
            Assert.That(peripheryDiff.Items.Where(i => i.Changed).Select(i => i.Item.Label), Is.EquivalentTo(new[] { "名称", "类型" }));

            Assert.That(editDiff.Items.Where(i => i.Changed).Select(i => i.Item.Label), Is.EqualTo(new[] { "简介" }));
        });
    }
}
