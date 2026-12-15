using CnGalWebSite.MainSite.Shared.Components.Features.Examine;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class RecordTextDiffTests
{
    [Test]
    public void ChangedTextIsSplitIntoRemovedAndAddedSegmentsForEachSide()
    {
        const string beforeText = "这是旧的内容。";
        const string afterText = "这是新的内容。";

        var before = RecordTextDiff.BuildSide(beforeText, afterText, beforeSide: true);
        var after = RecordTextDiff.BuildSide(beforeText, afterText, beforeSide: false);

        Assert.Multiple(() =>
        {
            Assert.That(string.Concat(before.Select(segment => segment.Text)), Is.EqualTo(beforeText));
            Assert.That(string.Concat(after.Select(segment => segment.Text)), Is.EqualTo(afterText));
            Assert.That(before.Any(segment => segment.Change == RecordTextChangeKind.Removed && segment.Text.Contains('旧')), Is.True);
            Assert.That(after.Any(segment => segment.Change == RecordTextChangeKind.Added && segment.Text.Contains('新')), Is.True);
            Assert.That(before.Any(segment => segment.Change == RecordTextChangeKind.Added), Is.False);
            Assert.That(after.Any(segment => segment.Change == RecordTextChangeKind.Removed), Is.False);
        });
    }

    [Test]
    public void AddedTextIsOnlyRenderedOnTheAfterSide()
    {
        var before = RecordTextDiff.BuildSide("abc def", "abc xyz def", beforeSide: true);
        var after = RecordTextDiff.BuildSide("abc def", "abc xyz def", beforeSide: false);

        Assert.Multiple(() =>
        {
            Assert.That(string.Concat(before.Select(segment => segment.Text)), Is.EqualTo("abc def"));
            Assert.That(string.Concat(after.Select(segment => segment.Text)), Is.EqualTo("abc xyz def"));
            Assert.That(before.All(segment => segment.Change == RecordTextChangeKind.Unchanged), Is.True);
            Assert.That(after.Any(segment => segment.Change == RecordTextChangeKind.Added && segment.Text.Contains("xyz")), Is.True);
        });
    }

    [Test]
    public void LongSharedPrefixDoesNotDegradeIntoQuadraticStringCopying()
    {
        var prefix = new string('中', 100_000);
        var before = prefix + "旧";
        var after = prefix + "新";

        var beforeSegments = RecordTextDiff.BuildSide(before, after, beforeSide: true);
        var afterSegments = RecordTextDiff.BuildSide(before, after, beforeSide: false);

        Assert.Multiple(() =>
        {
            Assert.That(string.Concat(beforeSegments.Select(segment => segment.Text)), Is.EqualTo(before));
            Assert.That(string.Concat(afterSegments.Select(segment => segment.Text)), Is.EqualTo(after));
            Assert.That(beforeSegments.Count, Is.LessThanOrEqualTo(2));
            Assert.That(afterSegments.Count, Is.LessThanOrEqualTo(2));
        });
    }

    [Test]
    public void HtmlDiffMarksInsertedAndDeletedContent()
    {
        var count = 0;
        var diff = RecordHtmlDiff.Build("<p>旧内容</p>", "<p>新内容</p>", ref count);
        Assert.That(diff.Before, Does.Contain("<del").And.Not.Contain("<ins"));
        Assert.That(diff.After, Does.Contain("<ins").And.Not.Contain("<del"));
        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public void SourceInsAndDelElementsAreNotConfusedWithGeneratedChanges()
    {
        const string source = "<p><del>retained</del><ins>text</ins>";
        var count = 0;
        var diff = RecordHtmlDiff.Build(source + "旧</p>", source + "新</p>", ref count);
        Assert.That(diff.Before, Does.StartWith(source).And.Contain("record-diff-deleted"));
        Assert.That(diff.After, Does.StartWith(source).And.Contain("record-diff-inserted"));
    }

    [Test]
    public void AttributeChangesRetainBothTargetsAndDoNotInterpretEntities()
    {
        const string source = "<p><a href=\"/old\">&lt;script&gt;</a><img src=\"/a.png\"></p>";
        var count = 0;
        var diff = RecordHtmlDiff.Build(source, source.Replace("/old", "/new").Replace("/a.png", "/b.png"), ref count);
        Assert.That(diff.Before, Is.EqualTo(source));
        Assert.That(diff.After, Does.Contain("/new").And.Contain("/b.png").And.Not.Contain("<script>"));
        Assert.That(diff.BeforeMarkup, Does.Contain("/old").And.Contain("/a.png"));
        Assert.That(diff.AfterMarkup, Does.Contain("/new").And.Contain("/b.png"));
    }

    [Test]
    public void MovedFormattingBoundaryWithTextEditProducesMarkupMarker()
    {
        var count = 0;
        var diff = RecordHtmlDiff.Build("<p><b>甲</b>乙</p>", "<p><b>甲乙</b>丙</p>", ref count);

        Assert.Multiple(() =>
        {
            Assert.That(diff.MarkupPosition, Is.EqualTo(1));
            Assert.That(diff.BeforeMarkup, Is.Not.Null.And.Contain("</b>"));
            Assert.That(diff.AfterMarkup, Is.Not.Null.And.Contain("</b>"));
            Assert.That(diff.BeforeMarkup, Is.Not.EqualTo(diff.AfterMarkup));
            Assert.That(diff.After, Does.Contain("<ins class=\"record-diff-inserted\" data-diff-pos=\"2\">丙</ins>"));
            Assert.That(count, Is.EqualTo(2));
        });
    }

    [Test]
    public void MergedParagraphBoundaryWithTextEditProducesMarkupMarker()
    {
        var count = 0;
        var diff = RecordHtmlDiff.Build("<p>甲</p><p>乙</p>", "<p>甲乙</p><p>丙</p>", ref count);

        Assert.Multiple(() =>
        {
            Assert.That(diff.MarkupPosition, Is.EqualTo(1));
            Assert.That(diff.BeforeMarkup, Is.Not.Null.And.Contain("</p>"));
            Assert.That(diff.AfterMarkup, Is.Not.Null.And.Contain("</p>"));
            Assert.That(diff.BeforeMarkup, Is.Not.EqualTo(diff.AfterMarkup));
            Assert.That(count, Is.EqualTo(2));
        });
    }

    [Test]
    public void MovedFormattingBoundaryInsideChangedAsciiWordProducesMarkupMarker()
    {
        var count = 0;
        var diff = RecordHtmlDiff.Build("<p><b>ab</b>c</p>", "<p><b>abc</b>d</p>", ref count);

        Assert.Multiple(() =>
        {
            Assert.That(diff.MarkupPosition, Is.EqualTo(1));
            Assert.That(diff.BeforeMarkup, Is.EqualTo("ab</b>c"));
            Assert.That(diff.AfterMarkup, Is.EqualTo("abc</b>d"));
            // Word-level text highlights are preserved.
            Assert.That(diff.Before, Does.Contain("<del class=\"record-diff-deleted\" data-diff-pos=\"2\">ab</del></b><del class=\"record-diff-deleted\" data-diff-pos=\"2\">c</del>"));
            Assert.That(diff.After, Does.Contain("<ins class=\"record-diff-inserted\" data-diff-pos=\"2\">abc</ins></b><ins class=\"record-diff-inserted\" data-diff-pos=\"2\">d</ins>"));
            Assert.That(count, Is.EqualTo(2));
        });
    }

    [Test]
    public void MovedFormattingBoundaryInsideDoubleEditedAsciiWordProducesMarkupMarker()
    {
        var count = 0;
        var diff = RecordHtmlDiff.Build("<p><b>ab</b>c</p>", "<p>x<b>abc</b>y</p>", ref count);

        Assert.Multiple(() =>
        {
            Assert.That(diff.MarkupPosition, Is.EqualTo(1));
            Assert.That(diff.BeforeMarkup, Is.EqualTo("ab</b>c"));
            Assert.That(diff.AfterMarkup, Is.EqualTo("xabc</b>y"));
            Assert.That(count, Is.EqualTo(2));
        });
    }

    [TestCase("<p>旧内容</p>", "<p>新内容</p>")]
    [TestCase("<p><b>甲</b>乙</p>", "<p><b>甲</b>乙丙</p>")]
    [TestCase("<p><b>旧</b>保留</p>", "<p><b>新</b>保留</p>")]
    [TestCase("<p>甲</p><p>旧</p>", "<p>甲</p><p>新</p>")]
    [TestCase("<p><b>ab</b>c</p>", "<p><b>ab</b>cd</p>")]
    [TestCase("<p><b>foo</b>bar</p>", "<p><b>foo</b>baz</p>")]
    [TestCase("<p><b>hi</b></p><p>there</p>", "<p><b>bye</b></p><p>world</p>")]
    public void OrdinaryTextEditsDoNotProduceMarkupMarkers(string before, string after)
    {
        var count = 0;
        var diff = RecordHtmlDiff.Build(before, after, ref count);

        Assert.Multiple(() =>
        {
            Assert.That(diff.MarkupPosition, Is.Null);
            Assert.That(diff.BeforeMarkup, Is.Null);
            Assert.That(diff.AfterMarkup, Is.Null);
            Assert.That(count, Is.EqualTo(1));
        });
    }

    [Test]
    public void LongTextKeepsStableParagraphBetweenTwoChanges()
    {
        var stable = new string('中', 9000);
        var result = RecordTextDiff.Build("旧\n" + stable + "\n旧", "新\n" + stable + "\n新");
        Assert.That(result.Any(s => s.Change == RecordTextChangeKind.Unchanged && s.Text.Contains(stable)), Is.True);
    }
}
