using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Makes the backups the administrators asked for and, once a day at the hour of the schedule, those of every active
/// organization and then of the platform, one after another. With several servers only the one that holds
/// <see cref="MasterLocks.BackupWork"/> works; the others look again a minute later. A backup that failed does not stop the
/// rest and waits for the next day; one a stopping server interrupted is made again, at most
/// <see cref="MaxAttempts"/> times a day. A server that was off at the hour catches up when it starts.
/// </summary>
/// <param name="scopes">Creates the scopes of the records.</param>
/// <param name="runner">Makes and records a backup.</param>
/// <param name="pruning">Deletes the scheduled backups the rules let go.</param>
/// <param name="queue">The signals of new requests.</param>
/// <param name="master">The master database's accounts (the lock).</param>
/// <param name="options">The settings of the backups.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class BackupService(
    IServiceScopeFactory scopes,
    BackupRunner runner,
    BackupPruning pruning,
    BackupQueue queue,
    MasterDatabase master,
    IOptions<BackupOptions> options,
    TimeProvider timeProvider,
    ILogger<BackupService> logger) : BackgroundService
{
    /// <summary>
    /// How often one scheduled backup is begun again after interruptions.
    /// </summary>
    internal const int MaxAttempts = 3;

    /// <summary>
    /// The longest pause between two rounds.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long the record of a backup is kept.
    /// </summary>
    private static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    /// <summary>
    /// After how long a run of an operator's command that never ended counts as interrupted: its process holds no lock this
    /// service could ask.
    /// </summary>
    private static readonly TimeSpan LongestOperatorRun = TimeSpan.FromDays(1);

    /// <summary>
    /// When this server last deleted old records.
    /// </summary>
    private DateTimeOffset _cleanedAt;

    /// <summary>
    /// Runs one round.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many backups it began.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await CleanAsync(cancellationToken);
        if (!await HasWorkAsync(cancellationToken))
        {
            return 0;
        }

        await using var held = await MasterLocks.TakeAsync(master.OwnerConnectionString, MasterLocks.BackupWork, wait: false, cancellationToken);
        if (held is null)
        {
            return 0;
        }

        await SettleInterruptedAsync(cancellationToken);
        DeleteUnfinished();
        var begun = new HashSet<Guid>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await held.EnsureHeldAsync(cancellationToken);
            if (await FindQueuedAsync(begun, cancellationToken) is { } queued)
            {
                begun.Add(queued);
                await TryAsync(token => runner.RunQueuedAsync(queued, token), cancellationToken);
            }
            else if ((await FindDueAsync(cancellationToken)).Find(t => !begun.Contains(KeyOf(t))) is { } due)
            {
                begun.Add(KeyOf(due));
                if (await TryAsync(token => runner.RunAsync(due, BackupTrigger.Scheduled, token), cancellationToken))
                {
                    await PruneAsync(due, cancellationToken);
                }
            }
            else
            {
                return begun.Count;
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _ = await RunOnceAsync(stoppingToken);
                _ = await queue.WaitAsync(Period, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogRoundFailed(logger, exception);
                await Task.Delay(Period, timeProvider, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>
    /// What stands for a target among the begun ones.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <returns>The organization; the empty identifier for the platform.</returns>
    private static Guid KeyOf(BackupTarget target) => target.OrganizationId ?? Guid.Empty;

    /// <summary>
    /// Makes a backup; its failure is recorded and logged by the runner and stops nothing else.
    /// </summary>
    /// <param name="backup">The work.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was made.</returns>
    private static async Task<bool> TryAsync(Func<CancellationToken, Task<BackupResult>> backup, CancellationToken cancellationToken)
    {
        try
        {
            _ = await backup(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The round of the backups failed; it runs again in a minute")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs that old backups were not deleted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    /// <param name="code">Whose backups.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The old scheduled backups of {Code} were not deleted; the next backup tries again")]
    private static partial void LogPruningFailed(ILogger logger, Exception exception, string code);

    /// <summary>
    /// Logs that the rest of killed backups was not deleted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "What killed backups left was not deleted; the next round of the backups tries again")]
    private static partial void LogUnfinishedKept(ILogger logger, Exception exception);

    /// <summary>
    /// The runs that cannot be under way any more once the lock is held.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <returns>Those of them.</returns>
    private IQueryable<BackupRun> LeftRunning(IQueryable<BackupRun> runs)
    {
        var before = timeProvider.GetUtcNow() - LongestOperatorRun;
        return runs.Where(r => r.Outcome == BackupOutcome.Running && (r.Trigger != BackupTrigger.Operator || r.StartedAt < before));
    }

    /// <summary>
    /// Whether anything is to be done, asked without the lock. A run under way on another server is something: only the lock
    /// tells it from one that was cut off.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> HasWorkAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await context.BackupRuns.AnyAsync(static r => r.Outcome == BackupOutcome.Queued, cancellationToken)
            || await LeftRunning(context.BackupRuns).AnyAsync(cancellationToken)
            || (await FindDueAsync(cancellationToken)).Count > 0;
    }

    /// <summary>
    /// Records the runs a stopped server or command left as interrupted.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SettleInterruptedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        foreach (var run in await LeftRunning(context.BackupRuns).ToListAsync(cancellationToken))
        {
            run.Interrupt(folder: null, timeProvider.GetUtcNow());
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes what backups that were killed left, before the disk is asked for more.
    /// </summary>
    private void DeleteUnfinished()
    {
        try
        {
            pruning.DeleteUnfinished();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogUnfinishedKept(logger, exception);
        }
    }

    /// <summary>
    /// The oldest request that waits.
    /// </summary>
    /// <param name="begun">Those this round began already.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its record, if there is one.</returns>
    private async Task<Guid?> FindQueuedAsync(HashSet<Guid> begun, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var waiting = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().BackupRuns.AsNoTracking()
            .Where(static r => r.Outcome == BackupOutcome.Queued)
            .OrderBy(static r => r.StartedAt)
            .ThenBy(static r => r.Id)
            .Select(static r => r.Id)
            .ToListAsync(cancellationToken);
        return waiting.Where(id => !begun.Contains(id)).Select(static id => (Guid?)id).FirstOrDefault();
    }

    /// <summary>
    /// The targets whose backup of the last slot was not made yet.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The platform last: its database then knows whoever and whatever the organizations' hold — somebody who came
    /// between the two backups would else have a position and no account (review R5-E08).</returns>
    private async Task<List<BackupTarget>> FindDueAsync(CancellationToken cancellationToken)
    {
        var schedule = options.Value.Schedule;
        if (!schedule.Enabled)
        {
            return [];
        }

        var slot = BackupSchedule.LastSlot(timeProvider.GetUtcNow(), schedule.Hour);
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var made = await context.BackupRuns.AsNoTracking()
            .Where(r => r.Trigger == BackupTrigger.Scheduled && r.StartedAt >= slot)
            .Select(static r => new { r.OrganizationId, r.Outcome })
            .ToListAsync(cancellationToken);
        var organizations = await context.Organizations.AsNoTracking()
            .Where(static o => o.State == OrganizationState.Active)
            .OrderBy(static o => o.Code)
            .Select(static o => new { o.Id, o.Code })
            .ToListAsync(cancellationToken);
        var targets = organizations.ConvertAll(static o => new BackupTarget(o.Id, o.Code));
        targets.Add(BackupTarget.Platform);
        targets.RemoveAll(target =>
        {
            var runs = made.Where(r => r.OrganizationId == target.OrganizationId).ToList();
            return runs.Exists(static r => r.Outcome != BackupOutcome.Interrupted) || runs.Count >= MaxAttempts;
        });
        return targets;
    }

    /// <summary>
    /// Deletes the scheduled backups of a target the rules let go, now that a newer one stands.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task PruneAsync(BackupTarget target, CancellationToken cancellationToken)
    {
        try
        {
            _ = await pruning.PruneAsync(target, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPruningFailed(logger, exception, target.Code);
        }
    }

    /// <summary>
    /// Deletes the records of a year ago, once a day.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CleanAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (now - _cleanedAt < TimeSpan.FromDays(1))
        {
            return;
        }

        var before = now - Retention;
        await using var scope = scopes.CreateAsyncScope();
        var runs = scope.ServiceProvider.GetRequiredService<MasterDbContext>().BackupRuns;

        // That a backup failed is told by its row alone: while its folder stands it must not pass for a sound one (review R5-F05).
        var failed = await runs.AsNoTracking()
            .Where(r => r.StartedAt < before && r.Outcome == BackupOutcome.Failed && r.Folder != null)
            .Select(static r => new { r.Id, r.Folder })
            .ToListAsync(cancellationToken);
        var kept = failed.Where(r => pruning.Holds(r.Folder!)).Select(static r => r.Id).ToList();
        _ = await runs
            .Where(r => r.StartedAt < before && !kept.Contains(r.Id))
            .OrderBy(static r => r.StartedAt)
            .ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        _cleanedAt = now;
    }
}
