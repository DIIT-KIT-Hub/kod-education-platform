using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Commands.DeleteDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Commands.EditDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Domain;
using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.Modules.Documents.Documents.Comments.Persistence;
using ODC.Modules.Documents.Documents.Comments.Queries.ListDocumentComments;
using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The comments of a document: who reads, writes, changes and deletes them, and who is told of a new one.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentCommentTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Whoever_sees_a_sent_document_reads_and_writes_its_comments()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerB);
        foreach (var user in new[] { World.AuthorA, World.SignerA, World.RegistrarA, World.UnitViewerHr })
        {
            Pass(TimeSpan.FromMinutes(1));
            (await Member(user).SendAsync(new AddDocumentCommentCommand(id, $"  Коментар {user.LastName}  "))).Ok();
        }

        Pass(TimeSpan.FromMinutes(1));
        (await Guest(World.SignerB).SendAsync(new AddDocumentCommentCommand(id, "Коментар гостя"))).Ok();

        var read = (await Guest(World.SignerB).SendAsync(new ListDocumentCommentsQuery(id))).Ok();
        Assert.True(read.CanWrite);
        Assert.Equal(5, read.Comments.TotalCount);
        Assert.Equal(("Коментар гостя", true, true), (read.Comments.Items[0].Body, read.Comments.Items[0].CanEdit, read.Comments.Items[0].CanDelete));
        Assert.Equal("Коментар Автор", read.Comments.Items[^1].Body);
        Assert.All(read.Comments.Items.Skip(1), static c => Assert.False(c.CanEdit || c.CanDelete));

        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new ListDocumentCommentsQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new AddDocumentCommentCommand(id, "Чужий"))).Failure());
        Assert.Equal(5, World.Audit.Entries.Count(static e => e.Action == AuditActions.DocumentCommentAdded));
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Details?.Contains("Коментар", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task The_comments_are_read_ten_a_page()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        for (var number = 1; number <= 11; number++)
        {
            await CommentAsync(World.AuthorA, id, $"Коментар {number}");
        }

        var first = (await Member(World.SignerA).SendAsync(new ListDocumentCommentsQuery(id))).Ok().Comments;
        Assert.Equal((10, 10, 11), (first.Items.Count, first.PageSize, first.TotalCount));
        Assert.Equal("Коментар 11", first.Items[0].Body);
        var second = (await Member(World.SignerA).SendAsync(new ListDocumentCommentsQuery(id, 2))).Ok().Comments;
        Assert.Equal("Коментар 1", Assert.Single(second.Items).Body);
    }

    [Fact]
    public async Task A_draft_and_an_archived_document_take_no_comments()
    {
        var draft = await RegisterAsync(submit: false);
        var refused = await Member(World.AuthorA).SendAsync(new AddDocumentCommentCommand(draft, "Зарано"));
        Assert.Equal(DocumentCommentDesk.ClosedErrorCode, refused.Error?.Code);

        var id = await RegisterAsync(submit: true, World.SignerA);
        var comment = await CommentAsync(World.AuthorA, id, "До архіву");
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived))).IsSuccess);

        var author = Member(World.AuthorA);
        var read = (await author.SendAsync(new ListDocumentCommentsQuery(id))).Ok();
        Assert.False(read.CanWrite);
        Assert.Equal(("До архіву", false, false), (read.Comments.Items[0].Body, read.Comments.Items[0].CanEdit, read.Comments.Items[0].CanDelete));
        Assert.Equal(DocumentCommentDesk.ClosedErrorCode, (await author.SendAsync(new AddDocumentCommentCommand(id, "Запізно"))).Error?.Code);
        Assert.Equal(DocumentCommentDesk.ClosedErrorCode, (await author.SendAsync(new EditDocumentCommentCommand(id, comment, "Запізно"))).Error?.Code);
        Assert.Equal(DocumentCommentDesk.ClosedErrorCode, (await author.SendAsync(new DeleteDocumentCommentCommand(id, comment))).Error?.Code);
    }

    [Fact]
    public async Task A_participant_reads_only_what_was_written_since_they_were_put_on_the_route()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        var early = await CommentAsync(World.AuthorA, id, "Між нами");
        await RefuseAsync(id, World.SignerA);
        Pass(TimeSpan.FromHours(1));
        await CorrectAsync(id, "Виправлений наказ", submit: true, World.SignerA, World.SignerA2);
        await CommentAsync(World.AuthorA, id, "Для всіх");

        Assert.Equal(["Для всіх"], await BodiesAsync(World.SignerA2, id));
        Assert.Equal(["Для всіх", "Між нами"], await BodiesAsync(World.SignerA, id));
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA2).SendAsync(new DeleteDocumentCommentCommand(id, early))).Failure());
    }

    [Fact]
    public async Task Only_its_author_changes_a_comment()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        var comment = await CommentAsync(World.SignerA, id, "Перша думка");

        Assert.True((await Member(World.SignerA).SendAsync(new EditDocumentCommentCommand(id, comment, "Перша думка"))).IsSuccess);
        Assert.Null((await FirstAsync(World.SignerA, id)).EditedAt);
        Assert.DoesNotContain(AuditActions.DocumentCommentEdited, World.Audit.Actions());

        Assert.True((await Member(World.SignerA).SendAsync(new EditDocumentCommentCommand(id, comment, "Друга думка"))).IsSuccess);
        var changed = await FirstAsync(World.SignerA, id);
        Assert.Equal(("Друга думка", World.Clock.Now), (changed.Body, changed.EditedAt));

        Assert.Equal(ErrorType.Forbidden, (await Member(World.AuthorA).SendAsync(new EditDocumentCommentCommand(id, comment, "Не моя"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA2).SendAsync(new EditDocumentCommentCommand(id, comment, "Не моя"))).Failure());

        // A comment is changed only at the address of its own document.
        var other = await RegisterAsync(submit: true, World.SignerA);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new EditDocumentCommentCommand(other, comment, "Не там"))).Failure());
    }

    [Fact]
    public async Task Its_author_and_whoever_manages_the_document_delete_a_comment_and_its_place_stays()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        var own = await CommentAsync(World.SignerA, id, "Власний");
        var foreign = await CommentAsync(World.SignerA, id, "Зайвий");

        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA2).SendAsync(new DeleteDocumentCommentCommand(id, own))).Failure());
        Assert.True((await Member(World.SignerA).SendAsync(new DeleteDocumentCommentCommand(id, own))).IsSuccess);
        Assert.True((await Member(World.RegistrarA).SendAsync(new DeleteDocumentCommentCommand(id, foreign))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new DeleteDocumentCommentCommand(id, own))).Failure());

        var read = (await Member(World.AuthorA).SendAsync(new ListDocumentCommentsQuery(id))).Ok();
        Assert.Equal(2, read.Comments.TotalCount);
        Assert.All(read.Comments.Items, static c => Assert.True(c is { Body: null, DeletedAt: not null, CanEdit: false, CanDelete: false }));
        Assert.All(await Dated.DocumentComments.AsNoTracking().Select(static c => c.Body).ToListAsync(Token), static body => Assert.Empty(body));
    }

    [Fact]
    public async Task An_empty_text_and_one_that_is_too_long_are_refused()
    {
        var id = await RegisterAsync();

        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(new AddDocumentCommentCommand(id, "   "))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(new AddDocumentCommentCommand(id, new string('а', DocumentComment.BodyMaxLength + 1)))).Failure());
        Assert.True((await Member(World.AuthorA).SendAsync(new AddDocumentCommentCommand(id, new string('а', DocumentComment.BodyMaxLength)))).IsSuccess);
    }

    [Fact]
    public async Task A_comment_tells_the_author_and_the_participants_but_not_its_writer()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        await CommentAsync(World.SignerA, id, "Є питання");
        var second = await CommentAsync(World.SignerA, id, "Ще одне");

        var told = Assert.Single(await ToldAsync(World.AuthorA));
        Assert.Equal(2, told.Count);
        Assert.Contains(id.ToString(), told.Link, StringComparison.Ordinal);
        Assert.DoesNotContain("питання", told.Subject + told.Preview, StringComparison.Ordinal);
        Assert.Equal($"/documents/{id}#comment-{second}", told.Link);
        Assert.Single(await ToldAsync(World.SignerA2));
        Assert.Empty(await ToldAsync(World.SignerA));
        Assert.Empty(await ToldAsync(World.RegistrarA));

        // Opening the card is reading them.
        (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok();
        Assert.NotNull(Assert.Single(await ToldAsync(World.AuthorA)).ReadAt);
    }

    /// <summary>
    /// Writes a comment; a minute passes.
    /// </summary>
    /// <param name="user">Who writes it.</param>
    /// <param name="id">The document.</param>
    /// <param name="body">The text.</param>
    /// <returns>The comment.</returns>
    private async Task<Guid> CommentAsync(User user, Guid id, string body)
    {
        var comment = (await Member(user).SendAsync(new AddDocumentCommentCommand(id, body))).Ok();
        Pass(TimeSpan.FromMinutes(1));
        return comment;
    }

    /// <summary>
    /// The texts a person reads, the newest first.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>The texts.</returns>
    private async Task<IReadOnlyList<string?>> BodiesAsync(User user, Guid id)
        => [.. (await Member(user).SendAsync(new ListDocumentCommentsQuery(id))).Ok().Comments.Items.Select(static c => c.Body)];

    /// <summary>
    /// The newest comment a person reads.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>The comment.</returns>
    private async Task<DocumentCommentDto> FirstAsync(User user, Guid id)
        => (await Member(user).SendAsync(new ListDocumentCommentsQuery(id))).Ok().Comments.Items[0];

    /// <summary>
    /// The notifications of comments a person has.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The notifications.</returns>
    private async Task<IReadOnlyList<NotificationDto>> ToldAsync(User user)
        => [.. (await Member(user).SendAsync(new ListNotificationsQuery())).Items.Where(static n => n.Kind == NotificationKind.DocumentComment)];
}
