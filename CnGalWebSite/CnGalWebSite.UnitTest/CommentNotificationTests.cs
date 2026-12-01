using CnGalWebSite.APIServer.Application.Messages;
using CnGalWebSite.DataModel.Model;

namespace CnGalWebSite.UnitTest;

public class CommentNotificationTests
{
    private static readonly ApplicationUser Author = new() { Id = "author", UserName = "回复者" };

    [TestCase(true, "videos/index/42", "视频 A")]
    [TestCase(false, "space/index/owner", "空间主人")]
    public void ReplyLinksToTopicButNotifiesParentCommenter(bool video, string link, string title)
    {
        var comment = new Comment { Id = 23, Type = CommentType.ReplyComment, Text = "回复", ParentCodeNavigation = new() { ApplicationUserId = "parent" } };
        if (video)
        {
            comment.Video = new() { Id = 42, Name = "视频 A" };
        }
        else
        {
            comment.UserSpaceCommentManager = new() { ApplicationUserId = "owner", ApplicationUser = new() { UserName = "空间主人" } };
        }
        var message = CommentNotification.Create(comment, Author, "原话");
        Assert.Multiple(() =>
        {
            Assert.That(message.Link, Is.EqualTo(link));
            Assert.That(message.LinkTitle, Is.EqualTo(title));
            Assert.That(message.Text, Does.Contain($"『{title}』你的评论『原话』"));
            Assert.That(message.ApplicationUserId, Is.EqualTo("parent"));
            Assert.That(message.Type, Is.EqualTo(MessageType.CommentReply));
            Assert.That(message.AdditionalInfor, Is.EqualTo("23"));
        });
        comment.ParentCodeNavigation.ApplicationUserId = Author.Id;
        Assert.That(CommentNotification.Create(comment, Author, "原话"), Is.Null);
    }

    [Test]
    public void ArticleCommentUsesTheArticleOwnerAndKeepsItsLinkTitle()
    {
        var comment = new Comment { Type = CommentType.CommentArticle, Article = new() { Id = 9, Name = "unique", DisplayName = "显示名", CreateUserId = "owner" } };
        var message = CommentNotification.Create(comment, Author, null!);
        Assert.That(message.ApplicationUserId, Is.EqualTo("owner"));
        Assert.That(message.Link, Is.EqualTo("articles/index/9"));
        Assert.That(message.LinkTitle, Is.EqualTo("unique"));
        Assert.That(message.Text, Does.Contain("『显示名』"));
    }
}
