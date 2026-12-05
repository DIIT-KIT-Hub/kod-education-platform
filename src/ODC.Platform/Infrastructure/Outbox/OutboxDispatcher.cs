using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Delivers the outbox messages no request delivered (the process stopped after the save, a handler failed): every
/// <see cref="Period"/> the due messages of the master database and of every ready organization's database, each in a
/// scope of its own (an organization's in a scope with the organization entered). Several servers take turns per
/// database through a PostgreSQL advisory lock. Removes processed messages and inbox rows after
/// <see cref="KeepProcessed"/> and dead messages after <see cref="KeepDead"/>; <see cref="OutboxStatus"/> keeps the
/// counts for the health check.
/// </summary>
/// <param name="scopeFactory">Creates the scopes of the rounds.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="status">The counts of the last round.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    OrganizationRegistry registry,
    OrganizationSchema schema,
    OrganizationScopes scopes,
    OutboxStatus status,
    TimeProvider time,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    /// <summary>
    /// The most messages of one database delivered in a round.
    /// </summary>
    public const int BatchSize = 100;

    /// <summary>
    /// The key of the advisory lock of a database's outbox ("ODC outbox").
    /// </summary>
    internal const long LockKey = 0x4F44_434F_5554_4258;

    /// <summary>
    /// The pause between rounds.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long processed messages and inbox rows are kept.
    /// </summary>
    private static readonly TimeSpan KeepProcessed = TimeSpan.FromDays(7);

    /// <summary>
    /// How long dead messages are kept.
    /// </summary>
    private static readonly TimeSpan KeepDead = TimeSpan.FromDays(30);

    /// <summary>
    /// Runs one round over the master database and every ready organization's database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages delivered.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        RoundCounts total = default;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            total += await RoundAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<MasterDbContext>(), cancellationToken);
        }

        foreach (var organization in (await registry.AllAsync(cancellationToken)).Where(schema.IsReady))
        {
            try
            {
                await scopes.RunAsync(organization, async services => total += await RoundAsync(services, services.GetRequiredService<OrganizationDbContext>(), cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogOrganizationFailed(logger, organization.Code, exception);
            }
        }

        status.Record(total.Pending, total.Dead);
        return total.Processed;
    }

    /// <summary>
    /// Runs one round over one database: delivers its due messages and removes the old ones.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts of the database.</returns>
    internal async Task<RoundCounts> RoundAsync(IServiceProvider services, DbContext database, CancellationToken cancellationToken)
    {
        var relational = database.Database.IsRelational();
        if (relational)
        {
            await database.Database.OpenConnectionAsync(cancellationToken);
            if (!await database.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                // Another server delivers this database's messages now.
                await database.Database.CloseConnectionAsync();
                return default;
            }
        }

        try
        {
            var now = time.GetUtcNow();
            var due = await database.Set<OutboxMessage>()
                .Where(m => m.ProcessedAt == null && m.DeadAt == null && m.NextAttemptAt <= now)
                .OrderBy(static m => m.OccurredAt)
                .ThenBy(static m => m.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            var processed = await services.GetRequiredService<OutboxDelivery>().ProcessAsync(database, [.. due.Select(static m => (m, IntegrationEvents.Read(m)))], cancellationToken);
            if (relational)
            {
                var processedBefore = now - KeepProcessed;
                var deadBefore = now - KeepDead;
                await database.Set<OutboxMessage>().Where(m => (m.ProcessedAt != null && m.ProcessedAt < processedBefore) || (m.DeadAt != null && m.DeadAt < deadBefore)).ExecuteDeleteAsync(cancellationToken);
                await database.Set<InboxMessage>().Where(i => i.ProcessedAt < processedBefore).ExecuteDeleteAsync(cancellationToken);
            }

            var pending = await database.Set<OutboxMessage>().LongCountAsync(static m => m.ProcessedAt == null && m.DeadAt == null, cancellationToken);
            var dead = await database.Set<OutboxMessage>().LongCountAsync(static m => m.DeadAt != null, cancellationToken);
            return new RoundCounts(processed, pending, dead);
        }
        finally
        {
            if (relational)
            {
                await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
                await database.Database.CloseConnectionAsync();
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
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
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox round failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs an organization whose outbox was left out of a round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox of organization {Code} was left out of the round")]
    private static partial void LogOrganizationFailed(ILogger logger, string code, Exception exception);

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
}
