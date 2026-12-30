using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.UnitTests.Infrastructure.Persistence;

/// <summary>
/// A transaction that creates something, run again by the execution strategy: what the database committed before the connection
/// broke is not created twice, and what it did not commit is made.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class CreatingTransactionTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_lost_answer_to_a_commit_creates_nothing_twice()
    {
        // Review R9-E09.
        var (runs, answered, saved) = await CreateAsync(new LostCommits());

        Assert.Equal(1, runs);
        Assert.Equal([answered], saved);
    }

    [Fact]
    public async Task A_change_that_was_not_committed_is_made_again()
    {
        var (runs, answered, saved) = await CreateAsync(new LostCommits(isCommitted: false));

        Assert.Equal(2, runs);
        Assert.Equal([answered], saved);
    }

    /// <summary>
    /// Creates a row while the connection breaks around the commit.
    /// </summary>
    /// <param name="lost">The failure.</param>
    /// <returns>How many times the operation ran, what it answered and the rows there are.</returns>
    private async Task<(int Runs, Guid Answered, List<Guid> Saved)> CreateAsync(LostCommits lost)
    {
        await using var db = new OrganizationDbContext(lost.Retrying(database.OrganizationOptions));
        await using var watching = new OrganizationDbContext(database.OrganizationOptions);
        await watching.Database.ExecuteSqlAsync($"DROP TABLE IF EXISTS created_rows; CREATE TABLE created_rows (id uuid NOT NULL)", Token);
        var runs = 0;
        var answered = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                runs++;
                var id = Guid.NewGuid();
                await db.Database.ExecuteSqlAsync($"INSERT INTO created_rows (id) VALUES ({id})", ct);
                return id;
            },
            (id, ct) => db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM created_rows WHERE id = {id}) AS \"Value\"").SingleAsync(ct),
            Token);

        Assert.Equal(1, lost.Count);
        var saved = await watching.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM created_rows").ToListAsync(Token);
        await watching.Database.ExecuteSqlAsync($"DROP TABLE created_rows", Token);
        return (runs, answered, saved);
    }
}
