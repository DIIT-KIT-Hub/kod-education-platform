using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// Delivers the outbox messages a pointer names (singleton; a worker): under the advisory lock the dispatcher takes, it
/// reads the rows from the database and gives them to <see cref="OutboxDelivery.ProcessAsync"/>, so the order within a
/// batch, the inbox, the scopes of the handlers and the audit are exactly those of every other delivery. A pointer is
/// never trusted: it only names rows, those that are delivered, dead or put off by a failure are left alone, and what
/// cannot be delivered now is left to <see cref="OutboxDispatcher"/>.
/// </summary>
/// <param name="scopes">Creates the scopes of the deliveries.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="schedule">When the dispatcher visits each database.</param>
/// <param name="gate">Lets one delivery of this process into a database at a time.</param>
/// <param name="throttle">Limits the lines about databases that do not answer.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The cabinet's metrics (none in a container without them).</param>
internal sealed partial class PointerDelivery(
    IServiceScopeFactory scopes,
    OrganizationRegistry registry,
    OrganizationSchema schema,
    OutboxSchedule schedule,
    OutboxGate gate,
    LogThrottle throttle,
    TimeProvider time,
    ILogger<PointerDelivery> logger,
    OdcMetrics? metrics = null)
{
    /// <summary>
    /// The longest one pointer takes; far below the time after which the broker takes an unacknowledged message back.
    /// </summary>
    internal static readonly TimeSpan LongestDelivery = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The longest wait for the turn of this process in a database, and then for the lock of its outbox.
    /// </summary>
    internal static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The first pause between two tries for the lock.
    /// </summary>
    private static readonly TimeSpan ShortestPause = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The longest pause between two tries for the lock.
    /// </summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Delivers what a pointer names.
    /// </summary>
    /// <param name="pointer">The pointer.</param>
    /// <param name="cancellationToken">The cancellation token of the worker: a cancellation throws, and the pointer is
    /// not to be acknowledged (the handlers that had finished do not run again).</param>
    /// <returns>What became of it.</returns>
    public async Task<PointerOutcome> DeliverAsync(OutboxPointer pointer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestDelivery);
        PointerOutcome outcome;
        try
        {
            outcome = await FindAndDeliverAsync(pointer, limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            outcome = PointerOutcome.PutOff;
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            outcome = PointerOutcome.Failed;
            if (throttle.Count("broker-pointer-failed") is { } count)
            {
                LogFailed(logger, count, exception);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (outcome is PointerOutcome.PutOff or PointerOutcome.Failed)
        {
            schedule.Expect(pointer.Database ?? OutboxSchedule.Master, time.GetUtcNow() + OutboxMessage.Grace);
        }

        metrics?.RecordBrokerConsumed(NameOf(outcome));
        return outcome;
    }

    /// <summary>
    /// Reads the waiting rows a pointer names, and the first messages of their batches that wait too: a request that wrote
    /// many messages sends several pointers, and the first message may stand in another one.
    /// </summary>
    /// <param name="database">The bookkeeping context.</param>
    /// <param name="pointer">The pointer.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows, the first messages before the others.</returns>
    private static async Task<List<OutboxMessage>> ReadAsync(DbContext database, OutboxPointer pointer, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A row that failed waits for its own pause: a pointer sent again and again must not use its attempts up.
        var waiting = database.Set<OutboxMessage>().Where(m => m.ProcessedAt == null && m.DeadAt == null && (m.Attempts == 0 || m.NextAttemptAt <= now));
        var ids = pointer.Messages.ToList();
        var named = await waiting.Where(m => ids.Contains(m.Id)).OrderBy(static m => m.OccurredAt).ThenBy(static m => m.Id).ToListAsync(cancellationToken);
        var batches = named.Where(static m => !m.GoesFirst).Select(static m => m.Batch).Distinct().ToList();
        if (batches.Count == 0)
        {
            return named;
        }

        var taken = named.Select(static m => m.Id).ToList();
        var firsts = await waiting
            .Where(m => m.GoesFirst && batches.Contains(m.Batch) && !taken.Contains(m.Id))
            .OrderBy(static m => m.OccurredAt)
            .ThenBy(static m => m.Id)
            .ToListAsync(cancellationToken);
        return [.. firsts, .. named];
    }

    /// <summary>
    /// The outcome in the metrics.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>Its name.</returns>
    private static string NameOf(PointerOutcome outcome) => outcome switch
    {
        PointerOutcome.Delivered => "delivered",
        PointerOutcome.Nothing => "nothing",
        PointerOutcome.Unavailable => "unavailable",
        PointerOutcome.PutOff => "put_off",
        _ => "failed",
    };

    /// <summary>
    /// Logs pointers whose database did not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    /// <param name="exception">The last failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} pointer(s) to the outbox could not be followed; the messages were left to the dispatcher")]
    private static partial void LogFailed(ILogger logger, int count, Exception exception);

    /// <summary>
    /// Finds the database of a pointer and delivers there.
    /// </summary>
    /// <param name="pointer">The pointer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of it.</returns>
    private async Task<PointerOutcome> FindAndDeliverAsync(OutboxPointer pointer, CancellationToken cancellationToken)
    {
        Organization? here = null;
        if (pointer.Database is { } id)
        {
            here = await registry.FindAsync(id, cancellationToken);
            if (here is null || !schema.IsReady(here))
            {
                return PointerOutcome.Unavailable;
            }
        }

        var outcome = PointerOutcome.Nothing;
        await OrganizationScopes.RunAsServerAsync(scopes, here, async services =>
        {
            DbContext database = here is null ? services.GetRequiredService<MasterDbContext>() : services.GetRequiredService<OrganizationDbContext>();
            outcome = await VisitAsync(services, database, here, pointer, cancellationToken);
        });
        return outcome;
    }

    /// <summary>
    /// Delivers the rows of a pointer under the lock of the database's outbox.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <param name="database">The bookkeeping context.</param>
    /// <param name="here">The organization, or <see langword="null"/> for the master database.</param>
    /// <param name="pointer">The pointer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of it.</returns>
    private async Task<PointerOutcome> VisitAsync(IServiceProvider services, DbContext database, Organization? here, OutboxPointer pointer, CancellationToken cancellationToken)
    {
        // The pointers of one database wait here, without a connection: only the one whose turn it is opens one.
        using var turn = await gate.EnterAsync(here?.Id ?? OutboxSchedule.Master, LongestWait, cancellationToken);
        if (turn is null)
        {
            return PointerOutcome.PutOff;
        }

        // The lock belongs to the session, so the connection stays open from here to its release.
        await database.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!await TakeLockAsync(database, cancellationToken))
            {
                return PointerOutcome.PutOff;
            }

            try
            {
                var messages = await ReadAsync(database, pointer, time.GetUtcNow(), cancellationToken);
                if (messages.Count == 0)
                {
                    return PointerOutcome.Nothing;
                }

                await services.GetRequiredService<OutboxDelivery>().ProcessAsync(database, here, [.. messages.Select(static m => (m, (IIntegrationEvent?)null))], cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return PointerOutcome.Delivered;
            }
            finally
            {
                await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({OutboxDispatcher.LockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Takes the lock of the database's outbox, waiting for the process that delivers there now.
    /// </summary>
    /// <param name="database">The bookkeeping context with its connection open.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when it stayed taken for <see cref="LongestWait"/>.</returns>
    private async Task<bool> TakeLockAsync(DbContext database, CancellationToken cancellationToken)
    {
        var since = time.GetTimestamp();
        var pause = ShortestPause;
        while (!await database.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({OutboxDispatcher.LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
        {
            if (time.GetElapsedTime(since) >= LongestWait)
            {
                return false;
            }

            await Task.Delay(pause, time, cancellationToken);
            pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
        }

        return true;
    }
}
