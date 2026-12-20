using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.News.Commands.CreateNewsArticle;
using ODC.Modules.Communication.News.Commands.DeleteNewsArticle;
using ODC.Modules.Communication.News.Commands.RecordNewsView;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.News;

/// <summary>
/// Editing and deleting news: what an edit checks, publishing and returning to drafts, the index of the news of the whole
/// cabinet, and what goes away with an article.
/// </summary>
public sealed class NewsArticleTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The audit entries the requests wrote.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B; StewardA manages the news of A.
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
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article(_world.A.Id)))).Ok();
        Assert.Null(_world.Db.NewsArticles.Single().PublishedAt);

        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.S.Id) with { Title = "  Нове  ", Publish = true, IsPinned = true, AllowComments = false }))).IsSuccess);

        var edited = (await steward.SendAsync(new GetNewsArticleForEditQuery(id))).Ok();
        Assert.Equal(("Нове", true, false, (Guid?)_world.S.Id), (edited.Title, edited.IsPinned, edited.AllowComments, edited.Organization?.Id));
        var published = _world.Db.NewsArticles.AsNoTracking().Single().PublishedAt;
        Assert.NotNull(published);

        // Saving a published article again keeps the time it was first published.
        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.S.Id) with { Publish = true }))).IsSuccess);
        Assert.Equal(published, _world.Db.NewsArticles.AsNoTracking().Single().PublishedAt);
        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.S.Id)))).IsSuccess);
        Assert.Null(_world.Db.NewsArticles.AsNoTracking().Single().PublishedAt);
        Assert.Equal(["Створено «Заголовок»", "Змінено «Нове»", "Змінено «Заголовок»", "Змінено «Заголовок»"], _audit.Entries.Where(static e => e.Action == AuditActions.NewsChanged).Select(static e => e.Details));
    }

    [Fact]
    public async Task An_edit_without_text_title_or_a_real_organization_changes_nothing()
    {
        var steward = As(_world.StewardA);
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article(_world.A.Id)))).Ok();

        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new UpdateNewsArticleCommand(Guid.NewGuid(), Article(_world.A.Id)))).Failure());
        Assert.Equal("Напишіть текст новини.", (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.A.Id) with { Body = "<p> </p><script>alert(1)</script>" }))).Error?.Message);
        Assert.Equal(ErrorType.Validation, (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.A.Id) with { Title = " " }))).Failure());
        Assert.Equal(ErrorType.Validation, (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.A.Id) with { Summary = new string('а', 10_000) }))).Failure());
        Assert.Equal("Оберіть організацію новини.", (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.AHr.Id)))).Error?.Message);
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(null)))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new UpdateNewsArticleCommand(id, Article(_world.A.Id)))).Failure());

        var article = _world.Db.NewsArticles.AsNoTracking().Single();
        Assert.Equal(("Заголовок", "Анонс", (Guid?)_world.A.Id), (article.Title, article.Summary, article.OrganizationId));
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.NewsChanged);
    }

    [Fact]
    public async Task Only_published_news_of_the_whole_cabinet_are_in_the_index_of_every_organization()
    {
        var admin = As(_world.Admin);
        var id = (await admin.SendAsync(new CreateNewsArticleCommand(Article(null) with { Publish = true }))).Ok();
        Assert.Equal(id, Assert.Single(_world.Master.GeneralArticles.AsNoTracking()).ArticleId);

        Assert.True((await admin.SendAsync(new UpdateNewsArticleCommand(id, Article(null)))).IsSuccess);
        Assert.Empty(_world.Master.GeneralArticles.AsNoTracking());

        Assert.True((await admin.SendAsync(new UpdateNewsArticleCommand(id, Article(null) with { Publish = true }))).IsSuccess);
        Assert.Single(_world.Master.GeneralArticles.AsNoTracking());
        Assert.True((await admin.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.A.Id) with { Publish = true }))).IsSuccess);
        Assert.Empty(_world.Master.GeneralArticles.AsNoTracking());

        Assert.True((await admin.SendAsync(new UpdateNewsArticleCommand(id, Article(null) with { Publish = true }))).IsSuccess);
        Assert.True((await admin.SendAsync(new DeleteNewsArticleCommand(id))).IsSuccess);
        Assert.Empty(_world.Master.GeneralArticles.AsNoTracking());
    }

    [Fact]
    public async Task Deleting_an_article_takes_its_images_and_discussion_with_it()
    {
        var steward = As(_world.StewardA);
        var image = (await steward.SendAsync(new UploadNewsImageCommand(new FileUpload(new MemoryStream([1, 2, 3, 4]), "photo.jpg", "image/jpeg", 4)))).Ok();
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article(_world.A.Id) with { Body = $"<p>Текст</p><img src=\"{image.Url}\">", Publish = true }))).Ok();
        (await As(_world.EmployeeA).SendAsync(new CommentOnNewsCommand(id, null, "Чудово"))).Ok();
        var other = _world.News("Інша", _world.A);

        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new DeleteNewsArticleCommand(id))).Failure());
        Assert.True((await steward.SendAsync(new DeleteNewsArticleCommand(id))).IsSuccess);

        Assert.Equal(other.Id, Assert.Single(_world.Db.NewsArticles.AsNoTracking()).Id);
        Assert.Empty(_world.Db.NewsComments.AsNoTracking());
        Assert.Empty(_world.Master.MediaFiles.AsNoTracking());
        Assert.DoesNotContain(image.Id, _world.Storage.Stored);
        Assert.Contains(AuditActions.NewsDeleted, _audit.Actions());
        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new DeleteNewsArticleCommand(id))).Failure());
    }

    [Fact]
    public async Task Every_reader_counts_once_for_a_published_article_and_a_draft_counts_nobody()
    {
        var steward = As(_world.StewardA);
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(Article(_world.A.Id)))).Ok();
        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new RecordNewsViewCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await steward.SendAsync(new RecordNewsViewCommand(Guid.NewGuid()))).Failure());
        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, Article(_world.A.Id) with { Publish = true }))).IsSuccess);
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
    /// <param name="organizationId">The organization of the article (null: the whole cabinet).</param>
    /// <returns>The article.</returns>
    private static SaveNewsCommand Article(Guid? organizationId)
        => new("Заголовок", "Анонс", "<p>Текст</p>", NewsCategory.News, IsPinned: false, Publish: false, null, RemoveCover: false, organizationId);

    /// <summary>
    /// Builds the services of a user that write their audit into <see cref="_audit"/>.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _world.As(user, _audit.Register);
}
