using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Delivers the outbox messages no request delivered (the process stopped after the save, a handler failed). Every
/// <see cref="Period"/> it visits only the databases <see cref="OutboxSchedule"/> expects a due message in (a save of
/// this server wrote messages a minute ago, a delivery failed and planned its next attempt, a visit found a later
/// message); every <see cref="SweepPeriod"/> it sweeps the master database and every ready organization's database with
/// one indexed read each (the waiting and the dead messages, the next due one) and visits those with a due message — so
/// it learns of what other servers or an earlier process left, keeps the health check's counts and removes old rows.
/// A visit takes the database's PostgreSQL advisory lock (several servers take turns), delivers at most
/// <see cref="BatchSize"/> messages in a scope of the database's organization and leaves the time of the next waiting
/// message. A quiet database costs one statement a minute; a busy one, a visit when something is due.
/// Processed messages go after <see cref="KeepProcessed"/>, dead messages after <see cref="KeepDead"/>, and the inbox rows
/// of a message only with it (at most every <see cref="CleanupPeriod"/> per database; review R4-W04).
/// </summary>
/// <param name="scopeFactory">Creates the scopes of the rounds.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="status">The counts of the last sweep.</param>
/// <param name="schedule">When each database may have a message due.</param>
/// <param name="gate">Lets one delivery of this process into a database at a time.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    OrganizationRegistry registry,
    OrganizationSchema schema,
    OrganizationScopes scopes,
    OutboxStatus status,
    OutboxSchedule schedule,
    OutboxGate gate,
    TimeProvider time,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    /// <summary>
    /// The most messages of one database delivered in a visit.
    /// </summary>
    public const int BatchSize = 100;

    /// <summary>
    /// The key of the advisory lock of a database's outbox ("ODC outbox").
    /// </summary>
    internal const long LockKey = 0x4F44_434F_5554_4258;

    /// <summary>
    /// The pause between rounds.
    /// </summary>
    internal static readonly TimeSpan Period = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often every database is read (what other servers left, the counts of the health check).
    /// </summary>
    internal static readonly TimeSpan SweepPeriod = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long processed messages are kept.
    /// </summary>
    private static readonly TimeSpan KeepProcessed = TimeSpan.FromDays(7);

    /// <summary>
    /// How long dead messages are kept.
    /// </summary>
    private static readonly TimeSpan KeepDead = TimeSpan.FromDays(30);

    /// <summary>
    /// How often old messages and inbox rows of one database are removed.
    /// </summary>
    private static readonly TimeSpan CleanupPeriod = TimeSpan.FromHours(1);

    /// <summary>
    /// When the old rows of each database were last removed (by database key).
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, DateTimeOffset> _cleaned = new();

    /// <summary>
    /// When the next sweep is due (the first round sweeps).
    /// </summary>
    private DateTimeOffset _nextSweep = DateTimeOffset.MinValue;

    /// <summary>
    /// Runs one round: a sweep when it is due, else a visit of the databases the schedule expects a message in.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages delivered.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var sweep = now >= _nextSweep;
        if (sweep)
        {
            _nextSweep = now + SweepPeriod;
        }

        RoundCounts total = default;
        if (sweep || schedule.TakeDue(OutboxSchedule.Master, now))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                total += await DispatchRoundAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<MasterDbContext>(), null, sweep, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The master's round failing never keeps the organizations' messages back.
                LogMasterFailed(logger, exception);
                schedule.Expect(OutboxSchedule.Master, now + Period);
            }
        }

        foreach (var organization in (await registry.GetAllAsync(cancellationToken)).Where(schema.IsReady))
        {
            if (!sweep && !schedule.TakeDue(organization.Id, now))
            {
                continue;
            }

            try
            {
                await scopes.RunAsync(organization, async services => total += await DispatchRoundAsync(services, services.GetRequiredService<OrganizationDbContext>(), organization, sweep, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Like the master's (review R4-Q07): a visit that failed — the database was down for a moment — is tried
                // again after a period, not only at the next sweep a minute later; the expectation it took is gone.
                LogOrganizationFailed(logger, organization.Code, exception);
                schedule.Expect(organization.Id, now + Period);
            }
        }

        if (sweep)
        {
            status.Record(total.Pending, total.Dead);
        }

        return total.Processed;
    }

    /// <summary>
    /// Runs one round over one database: in a sweep, reads its counts and visits it only when a message is due; else
    /// visits it. A visit delivers the due messages under the advisory lock and schedules the next waiting one.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <param name="database">The database.</param>
    /// <param name="here">Its organization, or <see langword="null"/> for the master database.</param>
    /// <param name="sweep">Whether this is a sweep (reads the counts, removes old rows when due).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts of the database (the waiting and dead ones only in a sweep).</returns>
    internal async Task<RoundCounts> DispatchRoundAsync(IServiceProvider services, DbContext database, Organization? here, bool sweep, CancellationToken cancellationToken)
    {
        var key = here?.Id ?? OutboxSchedule.Master;
        var now = time.GetUtcNow();
        if (sweep)
        {
            await CleanUpAsync(database, key, now, cancellationToken);
            var probe = await ProbeAsync(database, cancellationToken);
            if (probe.NextDue is not { } next || next > now)
            {
                if (probe.NextDue is { } later)
                {
                    schedule.Expect(key, later);
                }

                return new RoundCounts(0, probe.Pending, probe.Dead);
            }
        }

        var processed = await VisitAsync(services, database, here, key, cancellationToken);
        if (!sweep)
        {
            return new RoundCounts(processed ?? 0, 0, 0);
        }

        var after = await ProbeAsync(database, cancellationToken);
        return new RoundCounts(processed ?? 0, after.Pending, after.Dead);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Reads the outbox of a database with its indexes: the waiting messages, the dead ones and when the next is due.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts and the next due moment.</returns>
    private static async Task<Probe> ProbeAsync(DbContext database, CancellationToken cancellationToken) =>
        await database.Database.SqlQuery<Probe>($"""
            SELECT (SELECT count(*) FROM outbox_messages WHERE processed_at IS NULL AND dead_at IS NULL) AS pending,
                   (SELECT count(*) FROM outbox_messages WHERE dead_at IS NOT NULL) AS dead,
                   (SELECT min(next_attempt_at) FROM outbox_messages WHERE processed_at IS NULL AND dead_at IS NULL) AS next_due
            """).SingleAsync(cancellationToken);

    /// <summary>
    /// Adds to a visit's page the due first messages of the batches it holds that the page left out (review R4-V01): the
    /// page is cut by the moment the messages were written, so a batch whose first message was written after more than a
    /// page of due messages — a later save of the same request, many messages of other batches before it — would have its
    /// other messages put off to "now" visit after visit while the first one never came to the page, and the batch would
    /// never move. Taken in here, the first message is delivered (or fails and plans a later attempt, which takes the
    /// others off the page until then) before its batch waits for it, so every visit makes progress.
    /// </summary>
    /// <param name="database">The bookkeeping context.</param>
    /// <param name="page">The due messages of the page, oldest first.</param>
    /// <param name="now">The moment of the visit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first messages the page lacked, then the page.</returns>
    private static async Task<List<OutboxMessage>> WithTheirFirstsAsync(DbContext database, List<OutboxMessage> page, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var batches = page.Where(static m => !m.GoesFirst).Select(static m => m.Batch).Distinct().ToList();
        if (batches.Count == 0)
        {
            return page;
        }

        var taken = page.Select(static m => m.Id).ToList();
        var firsts = await database.Set<OutboxMessage>()
            .Where(m => m.GoesFirst && batches.Contains(m.Batch) && m.ProcessedAt == null && m.DeadAt == null && m.NextAttemptAt <= now && !taken.Contains(m.Id))
            .OrderBy(static m => m.OccurredAt)
            .ThenBy(static m => m.Id)
            .ToListAsync(cancellationToken);
        return firsts.Count == 0 ? page : [.. firsts, .. page];
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox round failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a round of the master database that failed (the organizations' rounds went on).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox of the master database was left out of the round")]
    private static partial void LogMasterFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs an organization whose outbox was left out of a round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox of organization {Code} was left out of the round")]
    private static partial void LogOrganizationFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Delivers the due messages of a database under its advisory lock and schedules the next waiting one.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <param name="database">The database (the bookkeeping context: it holds only the outbox and the inbox).</param>
    /// <param name="here">Its organization, or none.</param>
    /// <param name="key">Its key in the schedule.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages delivered, or <see langword="null"/> when a pointer's delivery of this process or another
    /// server delivers there.</returns>
    private async Task<int?> VisitAsync(IServiceProvider services, DbContext database, Organization? here, Guid key, CancellationToken cancellationToken)
    {
        using var turn = gate.TryEnter(key);
        if (turn is null)
        {
            // A pointer is being delivered there by this very process; look again in a moment, with no connection taken.
            schedule.Expect(key, time.GetUtcNow() + Period);
            return null;
        }

        await database.Database.OpenConnectionAsync(cancellationToken);
        if (!await database.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
        {
            // Another server delivers this database's messages now; look again in a moment.
            await database.Database.CloseConnectionAsync();
            schedule.Expect(key, time.GetUtcNow() + Period);
            return null;
        }

        try
        {
            var now = time.GetUtcNow();
            var due = await database.Set<OutboxMessage>()
                .Where(m => m.ProcessedAt == null && m.DeadAt == null && m.NextAttemptAt <= now)
                .OrderBy(static m => m.OccurredAt)
                .ThenByDescending(static m => m.GoesFirst)
                .ThenBy(static m => m.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            due = await WithTheirFirstsAsync(database, due, now, cancellationToken);
            var processed = due.Count == 0 ? 0 : await services.GetRequiredService<OutboxDelivery>().ProcessAsync(database, here, [.. due.Select(static m => (m, (IIntegrationEvent?)null))], cancellationToken);
            var next = await database.Set<OutboxMessage>()
                .Where(static m => m.ProcessedAt == null && m.DeadAt == null)
                .MinAsync(static m => (DateTimeOffset?)m.NextAttemptAt, cancellationToken);
            if (next is { } at)
            {
                schedule.Expect(key, at);
            }

            return processed;
        }
        finally
        {
            await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
            await database.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Removes the old processed and dead messages of a database and the inbox rows of the messages that are gone (at most
    /// once per <see cref="CleanupPeriod"/>). An inbox row lives as long as its message (review R4-W04): it is what keeps a
    /// later delivery from running a handler that already had the message, and a dead message may be brought back by the
    /// operator (<c>outbox retry</c>) for as long as it is kept — formerly its rows went after a week while it was kept a
    /// month, so a retry in the weeks between ran every handler that had already succeeded a second time. Only rows older
    /// than <see cref="KeepProcessed"/> are looked at: a younger message is never removed here, and a discarded one takes
    /// its rows with it (<see cref="OutboxAdministration"/>).
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="key">Its key.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CleanUpAsync(DbContext database, Guid key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_cleaned.TryGetValue(key, out var cleaned) && now - cleaned < CleanupPeriod)
        {
            return;
        }

        var processedBefore = now - KeepProcessed;
        var deadBefore = now - KeepDead;
        var messages = database.Set<OutboxMessage>();
        await messages.Where(m => m.ProcessedAt != null && m.ProcessedAt < processedBefore).OrderBy(static m => m.ProcessedAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        await messages.Where(m => m.DeadAt != null && m.DeadAt < deadBefore).OrderBy(static m => m.DeadAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        await database.Set<InboxMessage>().Where(i => i.ProcessedAt < processedBefore && !messages.Any(m => m.Id == i.MessageId)).ExecuteDeleteAsync(cancellationToken);
        _cleaned[key] = now;
    }

    /// <summary>
    /// The counts of a round.
    /// </summary>
    /// <param name="Processed">The messages delivered.</param>
    /// <param name="Pending">The messages still waiting.</param>
    /// <param name="Dead">The messages given up.</param>
    internal readonly record struct RoundCounts(int Processed, long Pending, long Dead)
    {
        /// <summary>
        /// Adds the counts of two rounds.
        /// </summary>
        /// <param name="left">The first counts.</param>
        /// <param name="right">The second counts.</param>
        /// <returns>The sums.</returns>
        public static RoundCounts operator +(RoundCounts left, RoundCounts right)
            => new(left.Processed + right.Processed, left.Pending + right.Pending, left.Dead + right.Dead);
    }

    /// <summary>
    /// What the read of a database's outbox found.
    /// </summary>
    /// <param name="Pending">The waiting messages.</param>
    /// <param name="Dead">The dead messages.</param>
    /// <param name="NextDue">When the next waiting message is due, if any.</param>
    private sealed record Probe(long Pending, long Dead, DateTimeOffset? NextDue);
}
