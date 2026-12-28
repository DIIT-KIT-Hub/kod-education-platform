using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Makes one backup and records it (<see cref="BackupRun"/>, the platform's audit trail): the schedule, the queue of the
/// administrators and the operator's command alike. What the server makes itself is read back whole when
/// <see cref="BackupScheduleOptions.VerifyAfter"/> says so; the operator's command only makes the backup, as it always did. A
/// record that cannot be written never fails a backup of the operator: it may be the last thing a broken cabinet can do.
/// </summary>
/// <param name="scopes">Creates the scopes of the records.</param>
/// <param name="work">Makes and reads backups.</param>
/// <param name="options">The settings of the backups.</param>
/// <param name="organizationOptions">Where the backups are.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class BackupRunner(
    IServiceScopeFactory scopes,
    IBackupWork work,
    IOptions<BackupOptions> options,
    IOptions<OrganizationOptions> organizationOptions,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<BackupRunner> logger)
{
    /// <summary>
    /// Makes a backup of the schedule or of the operator's command.
    /// </summary>
    /// <param name="target">What to back up.</param>
    /// <param name="trigger">Who began it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup; a failure is recorded and thrown on.</returns>
    public async Task<BackupResult> RunAsync(BackupTarget target, BackupTrigger trigger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var run = new BackupRun(target.OrganizationId, target.Code, trigger, requestedById: null, timeProvider.GetUtcNow());
        run.Begin(timeProvider.GetUtcNow());
        var recorded = true;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            context.BackupRuns.Add(run);
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (trigger == BackupTrigger.Operator && exception is not OperationCanceledException)
        {
            LogUnrecorded(logger, exception, target.Code);
            recorded = false;
        }

        return await MakeAsync(target, trigger, recorded ? run.Id : null, cancellationToken);
    }

    /// <summary>
    /// Makes a backup an administrator asked for.
    /// </summary>
    /// <param name="runId">Its record, still queued.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup; a failure is recorded and thrown on.</returns>
    internal async Task<BackupResult> RunQueuedAsync(Guid runId, CancellationToken cancellationToken)
    {
        BackupTarget target;
        BackupTrigger trigger;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var run = await context.BackupRuns.SingleAsync(r => r.Id == runId, cancellationToken);
            target = new BackupTarget(run.OrganizationId, run.Code);
            trigger = run.Trigger;
            run.Begin(timeProvider.GetUtcNow());
            await context.SaveChangesAsync(cancellationToken);
        }

        return await MakeAsync(target, trigger, runId, cancellationToken);
    }

    /// <summary>
    /// The size of a folder's files.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The bytes.</returns>
    private static long SizeOf(string folder)
    {
        var files = new DirectoryInfo(folder);
        return files.Exists ? files.EnumerateFiles().Sum(static f => f.Length) : 0;
    }

    /// <summary>
    /// The name of a backup's folder.
    /// </summary>
    /// <param name="made">The backup, if one was made.</param>
    /// <returns>The name without its path.</returns>
    private static string? NameOf(BackupResult? made) => made is null ? null : Path.GetFileName(Path.TrimEndingDirectorySeparator(made.Folder));

    /// <summary>
    /// The action of the audit entry of a finished backup.
    /// </summary>
    /// <param name="target">What was backed up.</param>
    /// <param name="failed">Whether it failed.</param>
    /// <returns>The action.</returns>
    private static string ActionOf(BackupTarget target, bool failed)
    {
        if (target.OrganizationId is null)
        {
            return failed ? AuditActions.PlatformBackupFailed : AuditActions.PlatformBackupMade;
        }

        return failed ? AuditActions.OrganizationBackupFailed : AuditActions.OrganizationBackupMade;
    }

    /// <summary>
    /// Who began a backup, for the audit trail.
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <returns>The words.</returns>
    private static string Describe(BackupTrigger trigger) => trigger switch
    {
        BackupTrigger.Scheduled => "за розкладом",
        BackupTrigger.Operator => "командою оператора",
        _ => "на запит адміністратора",
    };

    /// <summary>
    /// Logs a failed backup.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    /// <param name="code">What was backed up.</param>
    /// <param name="trigger">Who began it.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The backup of {Code} failed ({Trigger})")]
    private static partial void LogFailed(ILogger logger, Exception exception, string code, BackupTrigger trigger);

    /// <summary>
    /// Logs a finished backup.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">What was backed up.</param>
    /// <param name="trigger">Who began it.</param>
    /// <param name="folder">The folder's name.</param>
    /// <param name="size">Its size in bytes.</param>
    /// <param name="verified">Whether it was read back.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The backup of {Code} is made ({Trigger}): {Folder}, {Size} bytes, read back: {Verified}")]
    private static partial void LogMade(ILogger logger, string code, BackupTrigger trigger, string folder, long size, bool verified);

    /// <summary>
    /// Logs a backup whose record was not written.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    /// <param name="code">What was backed up.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The record of the backup of {Code} was not written; the backup itself does not depend on it")]
    private static partial void LogUnrecorded(ILogger logger, Exception exception, string code);

    /// <summary>
    /// Makes the backup, reads it back and records how it ended.
    /// </summary>
    /// <param name="target">What to back up.</param>
    /// <param name="trigger">Who began it.</param>
    /// <param name="runId">Its record, if there is one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup.</returns>
    private async Task<BackupResult> MakeAsync(BackupTarget target, BackupTrigger trigger, Guid? runId, CancellationToken cancellationToken)
    {
        BackupResult? made = null;
        DateTimeOffset? verifiedAt = null;
        try
        {
            made = await work.MakeAsync(target, trigger == BackupTrigger.Scheduled, cancellationToken);
            if (trigger != BackupTrigger.Operator && options.Value.Schedule.VerifyAfter)
            {
                await work.VerifyAsync(target, made.Folder, cancellationToken);
                verifiedAt = timeProvider.GetUtcNow();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var left = NameOf(made);
            await FinishAsync(runId, target, (run, now) => run.Interrupt(left, now), failed: null, details: null);
            throw;
        }
        catch (Exception exception)
        {
            LogFailed(logger, exception, target.Code, trigger);
            var problem = DescribeFailure(exception);
            var broken = NameOf(made);
            var brokenSize = made is null ? (long?)null : SizeOf(made.Folder);
            var what = broken is null ? "Не вдалося створити резервну копію" : $"Резервна копія {broken} не читається";
            await FinishAsync(runId, target, (run, now) => run.Fail(problem, broken, brokenSize, now), failed: true, $"{what} ({target.Code}, {Describe(trigger)}): {problem}");
            throw;
        }

        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(made.Folder));
        var size = SizeOf(made.Folder);
        var unreadable = made.UnreadableFiles.Count == 0
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{made.UnreadableFiles.Count} of its files do not read with the keys in the backup; the log or the command backup platform names them.");
        LogMade(logger, target.Code, trigger, folder, size, verifiedAt is not null);
        var read = verifiedAt is null ? "не перевірено читанням" : "перевірено читанням";
        await FinishAsync(
            runId,
            target,
            (run, now) => run.Succeed(folder, size, verifiedAt, unreadable, now),
            failed: false,
            string.Create(CultureInfo.InvariantCulture, $"Створено резервну копію {folder} ({target.Code}, {Describe(trigger)}): {size} байтів, {read}"));
        return made;
    }

    /// <summary>
    /// Describes a failure without secrets and without the path of the backups on this server.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>The text.</returns>
    private string DescribeFailure(Exception exception)
    {
        var root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, organizationOptions.Value.BackupRoot));
        return DeletionFailure.Describe(exception).Replace(root, "BackupRoot", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Writes how a backup ended, with its audit entry in the same save. Never cancelled: the backup is over.
    /// </summary>
    /// <param name="runId">The record, if there is one.</param>
    /// <param name="target">What was backed up.</param>
    /// <param name="settle">Changes the record.</param>
    /// <param name="failed">Whether it failed; <see langword="null"/> for one that was interrupted, which is not audited.</param>
    /// <param name="details">The details of the audit entry.</param>
    /// <returns>A task.</returns>
    private async Task FinishAsync(Guid? runId, BackupTarget target, Action<BackupRun, DateTimeOffset> settle, bool? failed, string? details)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var now = timeProvider.GetUtcNow();
            var run = runId is { } id ? await context.BackupRuns.SingleOrDefaultAsync(r => r.Id == id, CancellationToken.None) : null;
            if (run is not null)
            {
                settle(run, now);
            }

            if (failed is { } isFailure)
            {
                var administrator = run?.RequestedById is { } person ? await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == person, CancellationToken.None) : null;
                var entity = target.OrganizationId is null ? null : nameof(Organization);
                context.AuditEntries.Add(new AuditEntry(now, ActionOf(target, isFailure), administrator?.Id, administrator?.FullName, entity, target.OrganizationId?.ToString(), details, null));
            }

            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogUnrecorded(logger, exception, target.Code);
        }
    }
}
