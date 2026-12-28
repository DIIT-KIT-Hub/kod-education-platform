using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.UnitTests.Infrastructure.Persistence;

/// <summary>
/// The lock of a limit on a number of rows: only within a transaction, one holder at a time, and none in the way of another
/// limit or another owner.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class CountLimitsTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_lock_is_refused_outside_a_transaction()
    {
        await using var db = new OrganizationDbContext(database.OrganizationOptions);

        await Assert.ThrowsAsync<InvalidOperationException>(() => CountLimits.LockAsync(db, "limit", null, Token));
    }

    [Fact]
    public async Task The_lock_is_held_until_the_transaction_ends_and_only_for_its_limit_and_owner()
    {
        var owner = Guid.NewGuid();
        await using var first = new OrganizationDbContext(database.OrganizationOptions);
        await using var second = new OrganizationDbContext(database.OrganizationOptions);
        await using var holding = await first.Database.BeginTransactionAsync(Token);
        await using var waiting = await second.Database.BeginTransactionAsync(Token);
        await CountLimits.LockAsync(first, "limit", owner, Token);

        await CountLimits.LockAsync(second, "limit", Guid.NewGuid(), Token);
        await CountLimits.LockAsync(second, "limit", null, Token);
        await CountLimits.LockAsync(second, "another", owner, Token);
        var same = CountLimits.LockAsync(second, "limit", owner, Token);
        Assert.False(await IsGrantedAsync(second, same));

        await holding.CommitAsync(Token);
        await same.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    /// <summary>
    /// Whether a lock asked for was granted, as the server sees the connection that asks for it.
    /// </summary>
    /// <param name="db">The context that asks.</param>
    /// <param name="request">The request for the lock.</param>
    /// <returns><see langword="false"/> once the server says the request waits.</returns>
    private async Task<bool> IsGrantedAsync(OrganizationDbContext db, Task request)
    {
        var process = ((Npgsql.NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        await using var watching = new OrganizationDbContext(database.OrganizationOptions);
        await Eventually.UntilAsync(
            async () => request.IsCompleted
                || await watching.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = {process} AND locktype = 'advisory' AND NOT granted) AS \"Value\"").SingleAsync(Token),
            TimeSpan.FromSeconds(30),
            "the second request to wait for the lock");
        return request.IsCompleted;
    }
}
