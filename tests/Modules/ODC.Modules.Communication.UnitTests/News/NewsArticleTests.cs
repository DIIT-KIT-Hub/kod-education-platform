using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.News.Commands.CreateNewsArticle;
using ODC.Modules.Communication.News.Commands.DeleteNewsArticle;
using ODC.Modules.Communication.News.Commands.RecordNewsView;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.News;

/// <summary>
/// The cabinet's news: who writes and who reads them, what an edit checks, publishing and returning to drafts, the list,
/// and what goes away with an article.
/// </summary>
public sealed class NewsArticleTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The audit entries the requests wrote.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B; StewardA writes the news.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewsArticleTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public NewsArticleTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_edit_changes_the_article_publishes_it_or_returns_it_to_drafts_and_is_audited()
    {
        var steward = As(_world.StewardA);
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article()))).Ok();
        Assert.Null(_world.Master.NewsArticles.Single().PublishedAt);

        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article() with { Title = "  Нове  ", Publish = true, IsPinned = true, AllowComments = false }))).IsSuccess);

        var edited = (await steward.SendAsync(new GetNewsArticleForEditQuery(id))).Ok();
        Assert.Equal(("Нове", true, false), (edited.Title, edited.IsPinned, edited.AllowComments));
        var published = _world.Master.NewsArticles.AsNoTracking().Single().PublishedAt;
        Assert.NotNull(published);

        // Saving a published article again keeps the time it was first published.
        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article() with { Publish = true }))).IsSuccess);
        Assert.Equal(published, _world.Master.NewsArticles.AsNoTracking().Single().PublishedAt);
        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article()))).IsSuccess);
        Assert.Null(_world.Master.NewsArticles.AsNoTracking().Single().PublishedAt);
        Assert.Equal(["Створено «Заголовок»", "Змінено «Нове»", "Змінено «Заголовок»", "Змінено «Заголовок»"], _audit.Entries.Where(static e => e.Action == AuditActions.NewsChanged).Select(static e => e.Details));
    }

    [Fact]
    public async Task An_edit_without_text_or_title_changes_nothing()
    {
        var steward = As(_world.StewardA);
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article()))).Ok();

        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new UpdateNewsArticleCommand(Guid.NewGuid(), Article()))).Failure());
        Assert.Equal("Напишіть текст новини.", (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article() with { Body = "<p> </p><script>alert(1)</script>" }))).Error?.Message);
        Assert.Equal(ErrorType.Validation, (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article() with { Title = " " }))).Failure());
        Assert.Equal(ErrorType.Validation, (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article() with { Summary = new string('а', 10_000) }))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new UpdateNewsArticleCommand(id, Article()))).Failure());

        var article = _world.Master.NewsArticles.AsNoTracking().Single();
        Assert.Equal(("Заголовок", "Анонс"), (article.Title, article.Summary));
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.NewsChanged);
    }

    [Fact]
    public async Task Whoever_manages_the_news_edits_every_article_and_nobody_else_writes_any()
    {
        var written = (await As(_world.Admin).SendAsync(new CreateNewsArticleCommand(Article()))).Ok();
        var employee = As(_world.EmployeeB);

        Assert.True((await As(_world.StewardA).SendAsync(new UpdateNewsArticleCommand(written, Article() with { Title = "Правка" }))).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new CreateNewsArticleCommand(Article()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new UpdateNewsArticleCommand(written, Article()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new GetNewsArticleForEditQuery(written))).Failure());
        Assert.Equal("Правка", _world.Master.NewsArticles.AsNoTracking().Single().Title);
    }

    [Fact]
    public async Task A_person_without_any_permission_or_organization_reads_and_discusses_the_news()
    {
        var article = _world.News("Нова можливість");
        var draft = (await As(_world.StewardA).SendAsync(new CreateNewsArticleCommand(Article()))).Ok();
        var draftSlug = _world.Master.NewsArticles.AsNoTracking().Single(a => a.Id == draft).Slug;
        var reader = _world.As(_world.EmployeeB, [], static services => services.AddSingleton(new OrganizationContext()));

        Assert.Equal(article.Id, Assert.Single((await reader.SendAsync(new ListNewsQuery { IncludeDrafts = true })).Ok().Items).Id);
        var read = (await reader.SendAsync(new GetNewsArticleBySlugQuery(article.Slug))).Ok();
        Assert.Equal((article.Id, false, _world.Admin.Id), (read.Id, read.CanManage, read.Author.Id));
        Assert.Equal(ErrorType.NotFound, (await reader.SendAsync(new GetNewsArticleBySlugQuery(draftSlug))).Failure());
        Assert.Equal(1, (await reader.SendAsync(new RecordNewsViewCommand(article.Id))).Ok().ViewCount);
        Assert.Equal(ReactionKind.Like, (await reader.SendAsync(new ReactToNewsCommand(article.Id, null, ReactionKind.Like))).Ok().Mine);
        Assert.True((await reader.SendAsync(new CommentOnNewsCommand(article.Id, null, "Дякую"))).IsSuccess);

        var listed = Assert.Single((await reader.SendAsync(new ListNewsQuery())).Ok().Items);
        Assert.Equal((1, 1, 1), (listed.CommentCount, listed.ReactionCount, listed.ViewCount));
    }

    [Fact]
    public async Task The_list_shows_pinned_news_first_filters_them_and_shows_drafts_to_their_editors()
    {
        var steward = As(_world.StewardA);
        var pinned = (await steward.SendAsync(new CreateNewsArticleCommand(Article() with { Title = "Закріплена", IsPinned = true, Publish = true }))).Ok();
        var newer = (await steward.SendAsync(new CreateNewsArticleCommand(Article() with { Title = "Навчання", Category = "guide", Publish = true }))).Ok();
        var draft = (await steward.SendAsync(new CreateNewsArticleCommand(Article() with { Title = "Чернетка" }))).Ok();

        Assert.Equal([pinned, newer], (await steward.SendAsync(new ListNewsQuery())).Ok().Items.Select(static a => a.Id));
        Assert.Equal([newer], (await steward.SendAsync(new ListNewsQuery { Category = "guide" })).Ok().Items.Select(static a => a.Id));
        Assert.Equal([pinned], (await steward.SendAsync(new ListNewsQuery { Search = "Закріп" })).Ok().Items.Select(static a => a.Id));
        Assert.Contains(draft, (await steward.SendAsync(new ListNewsQuery { IncludeDrafts = true })).Ok().Items.Select(static a => a.Id));
        var second = (await steward.SendAsync(new ListNewsQuery { Page = 2, PageSize = 1 })).Ok();
        Assert.Equal((newer, 2), (Assert.Single(second.Items).Id, second.TotalCount));
    }

    [Fact]
    public async Task The_list_is_sorted_by_state_publication_and_author()
    {
        var steward = As(_world.StewardA);
        var draft = (await steward.SendAsync(new CreateNewsArticleCommand(Article() with { Title = "Чернетка" }))).Ok();
        var published = (await As(_world.Admin).SendAsync(new CreateNewsArticleCommand(Article() with { Title = "Опублікована", Publish = true }))).Ok();
        var pinned = (await steward.SendAsync(new CreateNewsArticleCommand(Article() with { Title = "Закріплена", IsPinned = true, Publish = true }))).Ok();

        // The databases of these tests stamp no moment of creation: the articles get theirs, a minute apart as they were written.
        var written = DateTimeOffset.UtcNow.AddHours(-1);
        foreach (var id in new[] { draft, published, pinned })
        {
            _world.Master.NewsArticles.Single(a => a.Id == id).CreatedAt = written;
            written = written.AddMinutes(1);
        }

        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        async Task<Guid[]> ListAsync(string sortBy, bool descending)
            => [.. (await steward.SendAsync(new ListNewsQuery { IncludeDrafts = true, SortBy = sortBy, Descending = descending })).Ok().Items.Select(static a => a.Id)];

        Assert.Equal([draft, published, pinned], await ListAsync("status", descending: false));
        Assert.Equal([pinned, published, draft], await ListAsync("status", descending: true));

        // A draft has no day of publication: it stands last either way.
        Assert.Equal([published, pinned, draft], await ListAsync("published", descending: false));
        Assert.Equal([pinned, published, draft], await ListAsync("published", descending: true));

        // admin before steward.a; the two of steward.a by their latest change either way.
        Assert.Equal([published, pinned, draft], await ListAsync("author", descending: false));
        Assert.Equal([pinned, draft, published], await ListAsync("author", descending: true));
    }

    [Fact]
    public async Task Deleting_an_article_takes_its_images_and_discussion_with_it()
    {
        var steward = As(_world.StewardA);
        var image = (await steward.SendAsync(new UploadNewsImageCommand(new FileUpload(new MemoryStream([1, 2, 3, 4]), "photo.jpg", "image/jpeg", 4)))).Ok();
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article() with { Body = $"<p>Текст</p><img src=\"{image.Url}\">", Publish = true }))).Ok();
        (await As(_world.EmployeeA).SendAsync(new CommentOnNewsCommand(id, null, "Чудово"))).Ok();
        var other = _world.News("Інша");

        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new DeleteNewsArticleCommand(id))).Failure());
        Assert.True((await steward.SendAsync(new DeleteNewsArticleCommand(id))).IsSuccess);

        Assert.Equal(other.Id, Assert.Single(_world.Master.NewsArticles.AsNoTracking()).Id);
        Assert.Empty(_world.Master.NewsComments.AsNoTracking());
        Assert.Empty(_world.Master.MediaFiles.AsNoTracking());
        Assert.DoesNotContain(image.Id, _world.Storage.Stored);
        Assert.Contains(AuditActions.NewsDeleted, _audit.Actions());
        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new DeleteNewsArticleCommand(id))).Failure());
    }

    [Fact]
    public async Task Every_reader_counts_once_for_a_published_article_and_a_draft_counts_nobody()
    {
        var steward = As(_world.StewardA);
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article()))).Ok();
        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new RecordNewsViewCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new RecordNewsViewCommand(Guid.NewGuid()))).Failure());
        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article() with { Publish = true }))).IsSuccess);
        var audited = _audit.Entries.Count;

        Assert.Equal(1, (await steward.SendAsync(new RecordNewsViewCommand(id))).Ok().ViewCount);
        Assert.Equal(1, (await steward.SendAsync(new RecordNewsViewCommand(id))).Ok().ViewCount);
        Assert.Equal(2, (await As(_world.EmployeeA).SendAsync(new RecordNewsViewCommand(id))).Ok().ViewCount);

        Assert.Equal(2, (await steward.SendAsync(new GetNewsArticleForEditQuery(id))).Ok().ViewCount);
        Assert.Equal(audited, _audit.Entries.Count);
    }

    /// <summary>
    /// Builds a draft of an article.
    /// </summary>
    /// <returns>The article.</returns>
    private static SaveNewsCommand Article()
        => new("Заголовок", "Анонс", "<p>Текст</p>", "feature", IsPinned: false, Publish: false, null, RemoveCover: false);

    /// <summary>
    /// Builds the services of a user that write their audit into <see cref="_audit"/>.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _world.As(user, _audit.Register);
}
