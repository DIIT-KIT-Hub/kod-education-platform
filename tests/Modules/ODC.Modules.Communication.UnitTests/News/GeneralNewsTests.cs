using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.UnitTests.News;

/// <summary>
/// The merge of the news of the whole cabinet reads from the index only the organizations that hold some, however many
/// articles the index lists, and leaves the choice of articles to each organization's own database.
/// </summary>
public sealed class GeneralNewsTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The number of index entries of the organization the request does not work in.
    /// </summary>
    private const int Entries = 3000;

    /// <summary>
    /// The SQL the master database receives.
    /// </summary>
    private readonly SqlRecorder _sql = new();

    /// <summary>
    /// The cabinet with organizations A and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="GeneralNewsTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public GeneralNewsTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(
            new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(_sql).Options,
            database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_index_is_read_as_one_row_per_organization_whatever_the_number_of_articles()
    {
        _world.Master.GeneralArticles.Add(new GeneralArticle(Guid.NewGuid(), _world.A.Id, DateTimeOffset.UtcNow));
        _world.Master.GeneralArticles.AddRange(Enumerable.Range(0, Entries).Select(i => new GeneralArticle(Guid.NewGuid(), _world.B.Id, DateTimeOffset.UtcNow.AddMinutes(-i))));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        _sql.Clear();
        var news = _world.As(_world.EmployeeA).Get<GeneralNews>();

        var others = await news.CountOthersAsync(TestContext.Current.CancellationToken);

        // Organizations are counted, not articles, and the index is asked for the organizations alone: its articles never
        // reach the request (the old read returned every identifier to group them in memory).
        Assert.Equal(1, others);
        var read = Assert.Single(_sql.Commands, static c => c.Contains("general_articles", StringComparison.Ordinal));
        Assert.Contains("DISTINCT", read, StringComparison.Ordinal);
        Assert.DoesNotContain("article_id", read, StringComparison.Ordinal);
    }
}
