using CnGalWebSite.APIServer.Application.Entries;
using CnGalWebSite.DataModel.ViewModel;

namespace CnGalWebSite.UnitTest;

public class EntryEditNamesTests
{
    [Test]
    public void OnlyNameBoundariesChange()
    {
        const string prose = "  保留缩进\n";
        var model = new EditMainViewModel { Name = "\tA · B　", DisplayName = "　甲 乙 ", BriefIntroduction = prose, Note = prose };
        Assert.That(EntryEditNames.Prepare(model).Successful, Is.True);
        Assert.That(model.Name, Is.EqualTo("A · B"));
        Assert.That(model.DisplayName, Is.EqualTo("甲 乙"));
        Assert.That(model.BriefIntroduction, Is.EqualTo(prose));
        Assert.That(model.Note, Is.EqualTo(prose));
        model.Name = "\t　";
        Assert.That(EntryEditNames.Prepare(model).Successful, Is.False);
    }

    [Test]
    public void NormalizationPrecedesDuplicateCreditAndBookingChecks()
    {
        var model = new EditAddInforViewModel
        {
            Staffs = [new() { Name = " A", PositionOfficial = "编剧" }, new() { Name = "A　", PositionOfficial = "编剧" }],
            Booking = new() { LotteryName = " 奖品 A　", Goals = [new() { Name = "目标" }, new() { Name = "\t目标　" }] }
        };
        Assert.That(EntryEditNames.Prepare(model).Error, Does.Contain("重复的项目"));
        model.Staffs.Clear();
        Assert.That(EntryEditNames.Prepare(model).Error, Does.Contain("重复的预约目标名称"));
        Assert.That(model.Booking.LotteryName, Is.EqualTo("奖品 A"));
    }

    [Test]
    public void RelationshipAndTagLookupsUseTrimmedNames()
    {
        var relations = new EditRelevancesViewModel();
        foreach (var group in new[] { relations.Games, relations.Groups, relations.Roles, relations.staffs, relations.videos, relations.articles, relations.news, relations.others })
        {
            group.Add(new() { DisplayName = "　外 传\t", DisPlayValue = " 留白 " });
            group.Add(new() { DisplayName = "\t" });
        }
        EntryEditNames.Prepare(relations);
        foreach (var group in new[] { relations.Games, relations.Groups, relations.Roles, relations.staffs, relations.videos, relations.articles, relations.news, relations.others })
        {
            Assert.That(group.Single().DisplayName, Is.EqualTo("外 传"));
            Assert.That(group.Single().DisPlayValue, Is.EqualTo(" 留白 "));
        }
        var tags = new EditEntryTagViewModel { Tags = [new() { DisplayName = " 游戏　" }] };
        Assert.That(EntryEditNames.Prepare(tags).Successful, Is.False, "顶级标签限制应作用于规范化后的名称");
    }
}
