using CnGalWebSite.DataModel.Model;
using System;

namespace CnGalWebSite.APIServer.Application.Messages;

internal static class CommentNotification
{
    internal static Message Create(Comment comment, ApplicationUser author, string parentExcerpt)
    {
        var (subject, link) = GetSubject(comment);
        string recipient, text, linkTitle = subject;
        MessageType type;
        switch (comment.Type)
        {
            case CommentType.CommentArticle:
                recipient = comment.Article.CreateUserId;
                type = MessageType.ArticleReply;
                text = $"在你的文章『{subject}』下回复了你『\n{comment.Text}\n』";
                linkTitle = comment.Article.Name;
                break;
            case CommentType.CommentUser:
                recipient = comment.UserSpaceCommentManager.ApplicationUserId;
                type = MessageType.SpaceReply;
                text = $"在你的空间下留言『\n{comment.Text}\n』";
                break;
            case CommentType.ReplyComment:
                recipient = comment.ParentCodeNavigation.ApplicationUserId;
                type = MessageType.CommentReply;
                text = $"在主题『{subject}』你的评论『{parentExcerpt}』下回复了你『\n{comment.Text}\n』";
                break;
            default:
                return null;
        }

        return recipient == author.Id ? null : new Message
        {
            ApplicationUserId = recipient,
            Title = author.UserName,
            Image = author.PhotoPath,
            PostTime = DateTime.Now.ToCstTime(),
            Type = type,
            Text = text,
            Link = link,
            LinkTitle = linkTitle,
            AdditionalInfor = comment.Id.ToString()
        };
    }

    private static (string Title, string Link) GetSubject(Comment comment) => comment switch
    {
        { Article: { } a } => (a.DisplayName ?? a.Name, $"articles/index/{a.Id}"),
        { Entry: { } e } => (e.DisplayName ?? e.Name, $"entries/index/{e.Id}"),
        { Periphery: { } p } => (p.DisplayName ?? p.Name, $"peripheries/index/{p.Id}"),
        { Vote: { } v } => (v.DisplayName ?? v.Name, $"votes/index/{v.Id}"),
        { Lottery: { } l } => (l.DisplayName ?? l.Name, $"lotteries/index/{l.Id}"),
        { Video: { } v } => (v.DisplayName ?? v.Name, $"videos/index/{v.Id}"),
        { UserSpaceCommentManager: { } space } => (space.ApplicationUser?.UserName ?? space.ApplicationUserId, $"space/index/{space.ApplicationUserId}"),
        _ => (null, string.Empty)
    };
}
