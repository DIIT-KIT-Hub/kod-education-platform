using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.News.Commands.CreateNewsArticle;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.News;

public sealed class NewsDiscussionTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewsDiscussionTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public NewsDiscussionTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_reader_has_one_reaction_that_changes_and_is_removed_by_choosing_it_again()
    {
        var article = _world.News("Свято", _world.A);
        var reader = _world.As(_world.EmployeeB);

        Assert.Equal(ReactionKind.Like, (await reader.SendAsync(new ReactToNewsCommand(article.Id, null, ReactionKind.Like))).Ok().Mine);
        var changed = (await reader.SendAsync(new ReactToNewsCommand(article.Id, null, ReactionKind.Love))).Ok();
        await _world.As(_world.EmployeeA).SendAsync(new ReactToNewsCommand(article.Id, null, ReactionKind.Love));
        var removed = (await reader.SendAsync(new ReactToNewsCommand(article.Id, null, ReactionKind.Love))).Ok();

        Assert.Equal(ReactionKind.Love, changed.Mine);
        Assert.Equal(1, changed.Total);
        Assert.Null(removed.Mine);
        Assert.Equal(1, removed.Total);
    }

    [Fact]
    public async Task A_reply_goes_under_the_very_comment_it_answers_and_names_its_author()
    {
        var article = _world.News("Новина", _world.A);
        var author = _world.As(_world.EmployeeA);
        var other = _world.As(_world.EmployeeB);

        var root = (await author.SendAsync(new CommentOnNewsCommand(article.Id, null, "Перший"))).Ok();
        var reply = (await other.SendAsync(new CommentOnNewsCommand(article.Id, root, "Відповідь"))).Ok();
        var deeper = (await author.SendAsync(new CommentOnNewsCommand(article.Id, reply, "Відповідь на відповідь"))).Ok();

        var thread = Assert.Single((await other.SendAsync(new GetNewsDiscussionQuery(article.Id, 1, 10, CommentSort.Newest))).Ok().Comments);
        Assert.Equal(2, thread.ReplyCount);
        var first = Assert.Single(thread.Replies);
        Assert.Equal(reply, first.Id);
        Assert.Equal(1, first.Depth);
        Assert.Equal(_world.EmployeeA.Id, first.ReplyTo?.Id);
        var second = Assert.Single(first.Replies);
        Assert.Equal(deeper, second.Id);
        Assert.Equal(2, second.Depth);
        Assert.Equal(_world.EmployeeB.Id, second.ReplyTo?.Id);
    }

    [Fact]
    public async Task Threads_of_equal_weight_read_in_the_order_they_were_written()
    {
        var article = _world.News("Новина", _world.A);
        var reader = _world.As(_world.EmployeeB);
        for (var i = 1; i <= 3; i++)
        {
            (await reader.SendAsync(new CommentOnNewsCommand(article.Id, null, $"Гілка {i}"))).Ok();
        }

        var best = (await reader.SendAsync(new GetNewsDiscussionQuery(article.Id, 1, 10, CommentSort.Best))).Ok();
        var oldest = (await reader.SendAsync(new GetNewsDiscussionQuery(article.Id, 1, 10, CommentSort.Oldest))).Ok();

        Assert.Equal(["Гілка 1", "Гілка 2", "Гілка 3"], best.Comments.Select(static c => c.Body));
        Assert.Equal(["Гілка 1", "Гілка 2", "Гілка 3"], oldest.Comments.Select(static c => c.Body));
    }

    [Fact]
    public async Task A_deleted_comment_keeps_its_branch_and_goes_away_with_the_last_reply()
    {
        var article = _world.News("Новина", _world.A);
        var author = _world.As(_world.EmployeeA);
        var other = _world.As(_world.EmployeeB);

        var root = (await author.SendAsync(new CommentOnNewsCommand(article.Id, null, "Перший"))).Ok();
        var reply = (await other.SendAsync(new CommentOnNewsCommand(article.Id, root, "Відповідь"))).Ok();
        Assert.True((await author.SendAsync(new DeleteNewsCommentCommand(article.Id, root))).IsSuccess);

        var discussion = (await other.SendAsync(new GetNewsDiscussionQuery(article.Id, 1, 10, CommentSort.Best))).Ok();
        var thread = Assert.Single(discussion.Comments);
        Assert.True(thread.IsDeleted);
        Assert.Equal(string.Empty, thread.Body);
        Assert.Equal(1, discussion.CommentCount);

        // Nobody can answer a deleted comment; when its last reply goes, the placeholder goes too.
        Assert.Equal(ErrorType.Validation, (await other.SendAsync(new CommentOnNewsCommand(article.Id, root, "Ще"))).Failure());
        Assert.True((await other.SendAsync(new DeleteNewsCommentCommand(article.Id, reply))).IsSuccess);
        Assert.Empty(_world.Db.NewsComments);
        Assert.Empty((await other.SendAsync(new GetNewsDiscussionQuery(article.Id, 1, 10, CommentSort.Best))).Ok().Comments);
    }

    [Fact]
    public async Task Threads_are_paged_with_their_whole_branches()
    {
        var article = _world.News("Новина", _world.A);
        var reader = _world.As(_world.EmployeeB);
        for (var i = 1; i <= 3; i++)
        {
            var thread = (await reader.SendAsync(new CommentOnNewsCommand(article.Id, null, $"Гілка {i}"))).Ok();
            (await reader.SendAsync(new CommentOnNewsCommand(article.Id, thread, $"Відповідь {i}"))).Ok();
        }

        var second = (await reader.SendAsync(new GetNewsDiscussionQuery(article.Id, 2, 2, CommentSort.Oldest))).Ok();
        Assert.Equal(3, second.ThreadCount);
        Assert.Equal(6, second.CommentCount);
        var last = Assert.Single(second.Comments);
        Assert.Equal("Гілка 3", last.Body);
        Assert.Equal("Відповідь 3", Assert.Single(last.Replies).Body);
    }

    [Fact]
    public async Task Only_the_author_edits_and_only_news_managers_of_the_organization_delete_other_comments()
    {
        var article = _world.News("Новина", _world.A);
        var comment = (await _world.As(_world.EmployeeB).SendAsync(new CommentOnNewsCommand(article.Id, null, "Текст"))).Ok();

        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeA).SendAsync(new EditNewsCommentCommand(article.Id, comment, "Чуже"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeA).SendAsync(new DeleteNewsCommentCommand(article.Id, comment))).Failure());

        // The comment is addressed through its own article only.
        var otherArticle = _world.News("Інша новина", _world.A);
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.StewardA).SendAsync(new DeleteNewsCommentCommand(otherArticle.Id, comment))).Failure());
        Assert.True((await _world.As(_world.StewardA).SendAsync(new DeleteNewsCommentCommand(article.Id, comment))).IsSuccess);
    }

    [Fact]
    public async Task Comments_can_be_switched_off_and_drafts_have_no_discussion()
    {
        var closed = _world.News("Без коментарів", _world.A);
        closed.Update(closed.Title, closed.Summary, closed.Body, closed.Category, isPinned: false, allowComments: false);
        var draft = _world.News("Чернетка", _world.A);
        draft.Unpublish();
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var reader = _world.As(_world.EmployeeB);

        Assert.Equal(ErrorType.Validation, (await reader.SendAsync(new CommentOnNewsCommand(closed.Id, null, "Текст"))).Failure());
        Assert.True((await reader.SendAsync(new ReactToNewsCommand(closed.Id, null, ReactionKind.Wow))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await reader.SendAsync(new GetNewsDiscussionQuery(draft.Id, 1, 10, CommentSort.Best))).Failure());
    }

    [Fact]
    public async Task Article_images_are_attached_on_save_and_deleted_when_the_text_drops_them()
    {
        var services = _world.As(_world.StewardA);
        var first = (await services.SendAsync(new UploadNewsImageCommand(Upload()))).Ok();
        var second = (await services.SendAsync(new UploadNewsImageCommand(Upload()))).Ok();
        var gallery = $"<div data-type=\"gallery\"><img src=\"{second.ThumbnailUrl}\" data-full=\"{second.Url}\"></div>";
        var command = new SaveNewsCommand("Фото", "Анонс", $"<p>Текст</p><img src=\"{first.Url}\">{gallery}", NewsCategory.News, false, true, null, false, _world.A.Id);

        var id = (await services.SendAsync(new CreateNewsArticleCommand(command))).Ok();
        Assert.All(_world.Master.MediaFiles, m => Assert.Equal(id, m.NewsArticleId));

        Assert.True((await services.SendAsync(new UpdateNewsArticleCommand(id, command with { Body = gallery }))).IsSuccess);
        Assert.DoesNotContain(first.Id, _world.Storage.Stored);
        Assert.Contains(second.Id, _world.Storage.Stored);
        Assert.Equal(second.Id, Assert.Single(_world.Master.MediaFiles).Id);
        Assert.Contains(MediaUrls.Of(second.Id), (await services.SendAsync(new GetNewsArticleForEditQuery(id))).Ok().BodyHtml, StringComparison.Ordinal);
    }

    /// <summary>
    /// Creates an upload of a few bytes (the fake processor accepts anything).
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Upload() => new(new MemoryStream([1, 2, 3, 4]), "photo.jpg", "image/jpeg", 4);
}
