using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Communication.UnitTests.News;

/// <summary>
/// The rules of a news comment without a database: the branch it belongs to and how deep it may go.
/// </summary>
public sealed class NewsCommentDomainTests
{
    /// <summary>
    /// The article of the comments.
    /// </summary>
    private static readonly Guid Article = Guid.CreateVersion7();

    /// <summary>
    /// The author of the comments.
    /// </summary>
    private static readonly Guid Author = Guid.CreateVersion7();

    [Fact]
    public void A_reply_belongs_to_the_thread_of_its_top_level_comment_one_level_deeper()
    {
        var top = new NewsComment(Article, Author, null, "Перший");
        var reply = new NewsComment(Article, Author, top, "Відповідь");
        var deeper = new NewsComment(Article, Author, reply, "Ще глибше");

        Assert.Equal((0, top.Id, (Guid?)null), (top.Depth, top.RootId, top.ParentId));
        Assert.Equal((1, top.Id, (Guid?)top.Id), (reply.Depth, reply.RootId, reply.ParentId));
        Assert.Equal((2, top.Id, (Guid?)reply.Id), (deeper.Depth, deeper.RootId, deeper.ParentId));
    }

    [Fact]
    public void A_branch_goes_as_deep_as_the_limit_and_no_deeper()
    {
        var comment = new NewsComment(Article, Author, null, "0");
        while (comment.Depth < NewsComment.MaxDepth)
        {
            comment = new NewsComment(Article, Author, comment, comment.Depth.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.Equal(NewsComment.MaxDepth, comment.Depth);
        var failure = Assert.Throws<DomainException>(() => new NewsComment(Article, Author, comment, "Надто глибоко"));
        Assert.Equal("Гілка обговорення задовга. Дайте відповідь на коментар вище.", failure.Message);
    }

    [Fact]
    public void A_reply_to_a_comment_of_another_article_is_refused()
    {
        var other = new NewsComment(Guid.CreateVersion7(), Author, null, "Інша стаття");

        Assert.Throws<DomainException>(() => new NewsComment(Article, Author, other, "Відповідь"));
    }

    [Fact]
    public void An_edit_is_announced_without_its_text_and_only_when_the_text_changed()
    {
        // Review R4-C03: a notification may quote the former text.
        var comment = new NewsComment(Article, Author, null, "Було");
        comment.TakeIntegrationEvents();

        comment.Edit(" Було ", DateTimeOffset.UnixEpoch);
        Assert.Empty(comment.TakeIntegrationEvents());

        comment.Edit("Стало", DateTimeOffset.UnixEpoch);
        Assert.Equal(new NewsCommentEdited(Article, comment.Id), Assert.Single(comment.TakeIntegrationEvents()));
    }

    [Fact]
    public void A_deletion_is_announced_by_the_comment_itself()
    {
        var comment = new NewsComment(Article, Author, null, "Текст");
        comment.TakeIntegrationEvents();

        comment.AnnounceDeletion();

        Assert.Equal(new ContentDeleted(comment.Id), Assert.Single(comment.TakeIntegrationEvents()));
    }

    [Fact]
    public void An_edit_changes_the_text_and_marks_the_time_but_not_of_a_deleted_comment()
    {
        var comment = new NewsComment(Article, Author, null, "Було");
        var moment = new DateTimeOffset(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);

        comment.Edit("  Стало  ", moment);
        Assert.Equal(("Стало", (DateTimeOffset?)moment), (comment.Body, comment.EditedAt));
        Assert.Throws<DomainException>(() => comment.Edit(" ", moment));
        Assert.Throws<DomainException>(() => comment.Edit(new string('а', NewsComment.BodyMaxLength + 1), moment));

        comment.Delete();
        Assert.Equal((true, string.Empty), (comment.IsDeleted, comment.Body));
        Assert.Equal("Коментар видалено.", Assert.Throws<DomainException>(() => comment.Edit("Знову", moment)).Message);
        Assert.Equal("Коментар видалено.", Assert.Throws<DomainException>(() => new NewsComment(Article, Author, comment, "Відповідь")).Message);
    }
}
