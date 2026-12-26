using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// The queue of the member copies waiting to be written (<see cref="MemberRepair"/>, the master's
/// <c>member_repairs</c>), shared by every process and kept through a restart: the copies of an account that changed,
/// written into the queue by the very transaction that changes the account (so neither a crash nor a lost database
/// connection between the two databases loses them), and those an organization's database refused. A real change of the
/// profile is copied by its request right after the commit, which then removes the row; what is left —
/// a sign-in, a request cut off, a database that was down — <see cref="MemberRepairService"/> writes.
/// </summary>
/// <remarks>
/// Every statement that waits for the locks of several rows takes them in the order of the accounts, so two of them never
/// wait for each other.
/// </remarks>
/// <param name="scopes">Creates scopes of the master database.</param>
/// <param name="time">The clock.</param>
public sealed class MemberRepairs(IServiceScopeFactory scopes, TimeProvider time)
{
    /// <summary>
    /// How many rows one claim takes at most.
    /// </summary>
    public const int BatchSize = 200;

    /// <summary>
    /// How long the request that changed a profile has to write the copies itself before the queue does.
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long a claimed row belongs to the process that claimed it.
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The pause after the first failure; every further one doubles it.
    /// </summary>
    public static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The longest pause between two attempts (a row is never given up).
    /// </summary>
    public static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Asks for the copies of accounts: a new row, or the row there is with a new revision, due at the earlier moment. An
    /// account or an organization deleted meanwhile asks for nothing.
    /// </summary>
    private const string QueueSql = """
        INSERT INTO member_repairs (id, user_id, organization_id, revision, attempts, next_attempt_at, created_at)
        SELECT gen_random_uuid(), u.id, @organization, 1, 0, q.due, @now
        FROM unnest(@users, @due) AS q (user_id, due)
        JOIN users AS u ON u.id = q.user_id
        WHERE @organization IS NULL OR EXISTS (SELECT 1 FROM organizations AS o WHERE o.id = @organization)
        ORDER BY u.id
        ON CONFLICT (user_id, organization_id) DO UPDATE
        SET revision = member_repairs.revision + 1, next_attempt_at = LEAST(member_repairs.next_attempt_at, EXCLUDED.next_attempt_at)
        RETURNING id, user_id, revision
        """;

    /// <summary>
    /// Removes the rows whose copies were written, while nobody asked again. A row somebody holds is being asked for
    /// again right now: it stays.
    /// </summary>
    private const string CompleteSql = """
        WITH done AS MATERIALIZED (
            SELECT r.id
            FROM member_repairs AS r
            JOIN unnest(@ids, @revisions) AS t (id, revision) ON t.id = r.id AND t.revision = r.revision
            FOR UPDATE OF r SKIP LOCKED)
        DELETE FROM member_repairs AS r USING done WHERE r.id = done.id
        RETURNING r.id
        """;

    /// <summary>
    /// Counts a failed attempt of claimed rows and puts them off.
    /// </summary>
    private const string FailSql = """
        WITH failed AS MATERIALIZED (
            SELECT r.id
            FROM member_repairs AS r
            JOIN unnest(@ids, @leases) AS t (id, lease) ON t.id = r.id AND t.lease = r.leased_until
            ORDER BY r.user_id
            FOR UPDATE OF r)
        UPDATE member_repairs AS r
        SET attempts = r.attempts + 1, leased_until = NULL, next_attempt_at = @now + LEAST(@first * power(2, LEAST(r.attempts, 20)), @longest)
        FROM failed WHERE r.id = failed.id
        """;

    /// <summary>
    /// Gives claimed rows back untried.
    /// </summary>
    private const string ReleaseSql = """
        WITH untried AS MATERIALIZED (
            SELECT r.id
            FROM member_repairs AS r
            JOIN unnest(@ids, @leases) AS t (id, lease) ON t.id = r.id AND t.lease = r.leased_until
            ORDER BY r.user_id
            FOR UPDATE OF r)
        UPDATE member_repairs AS r SET leased_until = NULL FROM untried WHERE r.id = untried.id
        """;

    /// <summary>
    /// Asks for the copies of changed accounts in every organization of theirs, inside the transaction that changes them.
    /// </summary>
    /// <param name="connection">The transaction's connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="accounts">The accounts, each once, and whether the request copies them itself after the commit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    public Task<IReadOnlyList<MemberRepairTicket>> QueueAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, IReadOnlyCollection<(Guid UserId, bool CopiedNow)> accounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(accounts);
        var now = time.GetUtcNow();
        return AskAsync(connection, transaction, null, [.. accounts.Select(static a => a.UserId)], [.. accounts.Select(a => a.CopiedNow ? now + Grace : now)], cancellationToken);
    }

    /// <summary>
    /// Asks for the copies of accounts in one organization, whose database did not take them.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task AddAsync(Guid organizationId, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var due = time.GetUtcNow() + FirstPause;
        return RunAsync((connection, token) => AskAsync(connection, null, organizationId, [.. userIds.Distinct()], due, token), cancellationToken);
    }

    /// <summary>
    /// Claims the rows that are due for <see cref="Lease"/>: another process skips them.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows, at most <see cref="BatchSize"/>.</returns>
    public async Task<IReadOnlyList<MemberRepairTicket>> ClaimAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var lease = now + Lease;
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();

        // The rows are chosen in a materialized query, read once (review R4-A03: SmtpEmailSender claims its e-mails so).
        var claimed = await master.MemberRepairs
            .FromSql($"WITH due AS MATERIALIZED (SELECT id FROM member_repairs WHERE next_attempt_at <= {now} AND (leased_until IS NULL OR leased_until <= {now}) ORDER BY next_attempt_at, id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED) UPDATE member_repairs AS r SET leased_until = {lease} FROM due WHERE r.id = due.id RETURNING r.*")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return [.. claimed.Select(static r => new MemberRepairTicket(r.Id, r.UserId, r.OrganizationId, r.Revision, r.LeasedUntil))];
    }

    /// <summary>
    /// Removes the rows whose copies were written. An account that asked again meanwhile, or whose row somebody else
    /// removed, may have had a newer copy overwritten by this one: it asks once more, so the latest profile is written last.
    /// </summary>
    /// <param name="tickets">The rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task CompleteAsync(IReadOnlyCollection<MemberRepairTicket> tickets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        if (tickets.Count == 0)
        {
            return;
        }

        var removed = await RunAsync((connection, token) => DeleteAsync(connection, tickets, token), cancellationToken);
        var overtaken = tickets.Where(t => !removed.Contains(t.Id)).ToList();
        foreach (var place in overtaken.GroupBy(static t => t.OrganizationId))
        {
            var accounts = place.Select(static t => t.UserId).Distinct().ToArray();
            await RunAsync((connection, token) => AskAsync(connection, null, place.Key, accounts, time.GetUtcNow(), token), cancellationToken);
        }

        await ReleaseAsync(overtaken, cancellationToken);
    }

    /// <summary>
    /// Puts claimed rows off after a failure, for twice as long as the time before (at most <see cref="LongestPause"/>).
    /// </summary>
    /// <param name="tickets">The rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task FailAsync(IReadOnlyCollection<MemberRepairTicket> tickets, CancellationToken cancellationToken)
        => SettleLeasesAsync(FailSql, tickets, cancellationToken);

    /// <summary>
    /// Gives claimed rows back at once, without counting an attempt.
    /// </summary>
    /// <param name="tickets">The rows; those that were never claimed are left alone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task ReleaseAsync(IReadOnlyCollection<MemberRepairTicket> tickets, CancellationToken cancellationToken)
        => SettleLeasesAsync(ReleaseSql, tickets, cancellationToken);

    /// <summary>
    /// Deletes the rows that still have the revision of their ticket.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="tickets">The rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows deleted.</returns>
    private static async Task<HashSet<Guid>> DeleteAsync(NpgsqlConnection connection, IReadOnlyCollection<MemberRepairTicket> tickets, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(CompleteSql, connection);
        command.Parameters.Add(new NpgsqlParameter<Guid[]>("ids", [.. tickets.Select(static t => t.Id)]));
        command.Parameters.Add(new NpgsqlParameter<long[]>("revisions", [.. tickets.Select(static t => t.Revision)]));
        var removed = new HashSet<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            removed.Add(reader.GetGuid(0));
        }

        return removed;
    }

    /// <summary>
    /// Asks for the copies of accounts that are due at one moment.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction, if one is open.</param>
    /// <param name="organizationId">The organization, or <see langword="null"/> for every one of the accounts.</param>
    /// <param name="userIds">The accounts, each once.</param>
    /// <param name="due">When they are due.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    private Task<IReadOnlyList<MemberRepairTicket>> AskAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid? organizationId, Guid[] userIds, DateTimeOffset due, CancellationToken cancellationToken)
        => AskAsync(connection, transaction, organizationId, userIds, [.. userIds.Select(_ => due)], cancellationToken);

    /// <summary>
    /// Asks for the copies of accounts.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction, if one is open.</param>
    /// <param name="organizationId">The organization, or <see langword="null"/> for every one of the accounts.</param>
    /// <param name="userIds">The accounts, each once.</param>
    /// <param name="due">When each is due.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    private async Task<IReadOnlyList<MemberRepairTicket>> AskAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid? organizationId, Guid[] userIds, DateTimeOffset[] due, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(QueueSql, connection, transaction);
        command.Parameters.Add(new NpgsqlParameter("organization", NpgsqlDbType.Uuid) { Value = organizationId is { } id ? id : DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter<Guid[]>("users", userIds));
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset[]>("due", due));
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("now", time.GetUtcNow()));
        var tickets = new List<MemberRepairTicket>(userIds.Length);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tickets.Add(new MemberRepairTicket(reader.GetGuid(0), reader.GetGuid(1), organizationId, reader.GetInt64(2)));
        }

        return tickets;
    }

    /// <summary>
    /// Runs a statement that ends the leases of claimed rows.
    /// </summary>
    /// <param name="sql">The statement.</param>
    /// <param name="tickets">The rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SettleLeasesAsync(string sql, IReadOnlyCollection<MemberRepairTicket> tickets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        var leased = tickets.Where(static t => t.LeasedUntil is not null).ToList();
        if (leased.Count == 0)
        {
            return;
        }

        await RunAsync(
            async (connection, token) =>
            {
                await using var command = new NpgsqlCommand(sql, connection);
                command.Parameters.Add(new NpgsqlParameter<Guid[]>("ids", [.. leased.Select(static t => t.Id)]));
                command.Parameters.Add(new NpgsqlParameter<DateTimeOffset[]>("leases", [.. leased.Select(static t => t.LeasedUntil!.Value)]));
                if (string.Equals(sql, FailSql, StringComparison.Ordinal))
                {
                    command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("now", time.GetUtcNow()));
                    command.Parameters.Add(new NpgsqlParameter<TimeSpan>("first", FirstPause));
                    command.Parameters.Add(new NpgsqlParameter<TimeSpan>("longest", LongestPause));
                }

                return await command.ExecuteNonQueryAsync(token);
            },
            cancellationToken);
    }

    /// <summary>
    /// Runs a statement on a connection of the master, again after a broken connection.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="work">The statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its result.</returns>
    private async Task<T> RunAsync<T>(Func<NpgsqlConnection, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MasterDbContext>().Database;
        return await database.CreateExecutionStrategy().ExecuteAsync(
            work,
            async (run, token) =>
            {
                await database.OpenConnectionAsync(token);
                try
                {
                    return await run((NpgsqlConnection)database.GetDbConnection(), token);
                }
                finally
                {
                    await database.CloseConnectionAsync();
                }
            },
            cancellationToken);
    }
}
