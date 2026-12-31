using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Deletes the scheduled backups the keep rules let go. It touches only folders the schedule named itself, whose manifest
/// reads and says they are of that very organization (or of this platform): a backup made by hand, one of another
/// installation, a folder that is being written and a link to elsewhere stay; what a scheduled backup that was killed left
/// (<c>…-scheduled.tmp</c>) goes a day later (<see cref="DeleteUnfinished"/>). A backup that was found not to read neither
/// counts as kept nor is deleted: the operator decides about it.
/// </summary>
/// <param name="scopes">Creates the scope of the records.</param>
/// <param name="master">The master database's accounts (the platform's name in its manifests).</param>
/// <param name="organizationOptions">Where the backups are.</param>
/// <param name="options">The keep rules.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class BackupPruning(
    IServiceScopeFactory scopes,
    MasterDatabase master,
    IOptions<OrganizationOptions> organizationOptions,
    IOptions<BackupOptions> options,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<BackupPruning> logger)
{
    /// <summary>
    /// How old the folder of a scheduled backup without its final name must be: no backup under way is.
    /// </summary>
    private static readonly TimeSpan LongestBackup = TimeSpan.FromDays(1);

    /// <summary>
    /// Gets the folder of the backups.
    /// </summary>
    public string Root => Path.GetFullPath(Path.Combine(environment.ContentRootPath, organizationOptions.Value.BackupRoot));

    /// <summary>
    /// Whether a folder of the backups is still there.
    /// </summary>
    /// <param name="folder">Its name.</param>
    /// <returns>The result.</returns>
    public bool Holds(string folder) => Directory.Exists(Path.Combine(Root, Path.GetFileName(folder)));

    /// <summary>
    /// Deletes the backups of a target the rules no longer keep.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names of the deleted folders, oldest first.</returns>
    public async Task<List<string>> PruneAsync(BackupTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        DeleteUnfinished();
        List<string> failed;
        await using (var scope = scopes.CreateAsyncScope())
        {
            failed = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().BackupRuns.AsNoTracking()
                .Where(r => r.OrganizationId == target.OrganizationId && r.Outcome == BackupOutcome.Failed && r.Folder != null)
                .Select(static r => r.Folder!)
                .ToListAsync(cancellationToken);
        }

        var found = await FindAsync(target, cancellationToken);
        var sound = found.Where(b => !failed.Contains(b.Name, StringComparer.Ordinal)).ToList();
        var deleted = new List<string>();
        foreach (var backup in BackupSchedule.FindExpired(sound, static b => b.MadeAt, options.Value.Schedule))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A deletion cut off leaves a .tmp folder, never half a backup under its name.
            var temporary = backup.Path + OrganizationBackups.TemporarySuffix;
            try
            {
                DurableMoves.MoveFolder(backup.Path, temporary);
                Directory.Delete(temporary, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // One folder somebody holds open keeps none of the others (review R5-F05).
                LogNotDeleted(logger, exception, backup.Name);
                continue;
            }

            LogPruned(logger, target.Code, backup.Name);
            deleted.Add(backup.Name);
        }

        return deleted;
    }

    /// <summary>
    /// Deletes what scheduled backups that were killed left, whoever they were of: each has the size of a whole backup, and a
    /// disk they fill fails every next one (review R5-E05). The moment in the name decides, not the clock of the disk.
    /// </summary>
    public void DeleteUnfinished()
    {
        var root = new DirectoryInfo(Root);
        if (!root.Exists)
        {
            return;
        }

        var before = timeProvider.GetUtcNow() - LongestBackup;
        foreach (var folder in root.EnumerateDirectories("*" + BackupSchedule.FolderSuffix + OrganizationBackups.TemporarySuffix).Where(static f => f.LinkTarget is null).ToList())
        {
            var match = ScheduledName().Match(folder.Name[..^OrganizationBackups.TemporarySuffix.Length]);
            if (match.Success
                && DateTimeOffset.TryParseExact(match.Groups["moment"].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var begun)
                && begun < before)
            {
                try
                {
                    folder.Delete(recursive: true);
                    LogUnfinishedDeleted(logger, folder.Name);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    LogNotDeleted(logger, exception, folder.Name);
                }
            }
        }
    }

    /// <summary>
    /// The folder names the schedule gives, with the moment the backup began.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("""^.+-(?<moment>\d{8}-\d{6})-scheduled\z""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScheduledName();

    /// <summary>
    /// Logs a deleted backup.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">What it was a backup of.</param>
    /// <param name="folder">Its folder.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The scheduled backup {Folder} of {Code} is older than the keep rules and was deleted")]
    private static partial void LogPruned(ILogger logger, string code, string folder);

    /// <summary>
    /// Logs what was deleted of a backup that never ended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="folder">Its folder.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The scheduled backup {Folder} was never finished (its process was killed) and was deleted")]
    private static partial void LogUnfinishedDeleted(ILogger logger, string folder);

    /// <summary>
    /// Logs a folder that could not be deleted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    /// <param name="folder">The folder.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The backup folder {Folder} could not be deleted; the next backup tries again")]
    private static partial void LogNotDeleted(ILogger logger, Exception exception, string folder);

    /// <summary>
    /// Logs a folder left alone.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="reason">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The backup folder {Folder} is left alone: its manifest does not read ({Reason})")]
    private static partial void LogUnreadable(ILogger logger, string folder, string reason);

    /// <summary>
    /// Finds the scheduled backups of a target.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backups.</returns>
    private async Task<List<ScheduledBackup>> FindAsync(BackupTarget target, CancellationToken cancellationToken)
    {
        var found = new List<ScheduledBackup>();
        var root = new DirectoryInfo(Root);
        if (!root.Exists)
        {
            return found;
        }

        foreach (var folder in root.EnumerateDirectories("*" + BackupSchedule.FolderSuffix).Where(static f => f.LinkTarget is null && ScheduledName().IsMatch(f.Name)).ToList())
        {
            try
            {
                var (content, _) = await BackupFolder.ReadManifestAsync(folder.FullName, cancellationToken);
                if (ReadMoment(content, target) is { } madeAt)
                {
                    found.Add(new ScheduledBackup(folder.FullName, folder.Name, madeAt));
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or JsonException or IOException or UnauthorizedAccessException)
            {
                var reason = exception.GetType().Name;
                LogUnreadable(logger, folder.Name, reason);
            }
        }

        return found;
    }

    /// <summary>
    /// Reads when a backup was made, if it is of the target.
    /// </summary>
    /// <param name="content">The manifest.</param>
    /// <param name="target">The target.</param>
    /// <returns>The moment, or <see langword="null"/> for a backup of something else.</returns>
    private DateTimeOffset? ReadMoment(byte[] content, BackupTarget target)
    {
        if (target.OrganizationId is { } id)
        {
            return JsonSerializer.Deserialize<BackupManifest>(content, BackupFolder.Json) is { } own && own.OrganizationId == id ? own.CreatedAt : null;
        }

        // An organization's manifest has no certificate.
        return JsonSerializer.Deserialize<PlatformBackupManifest>(content, BackupFolder.Json) is { Certificate.Length: > 0 } manifest && manifest.DatabaseName == master.DatabaseName
            ? manifest.CreatedAt
            : null;
    }
}
