namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Makes a backup and reads it back: what <see cref="BackupRunner"/> records and the schedule repeats.
/// </summary>
public interface IBackupWork
{
    /// <summary>
    /// Makes a backup.
    /// </summary>
    /// <param name="target">What to back up.</param>
    /// <param name="scheduled">Whether its folder gets the name of a scheduled one, which the schedule may delete later.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup.</returns>
    Task<BackupResult> MakeAsync(BackupTarget target, bool scheduled, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a backup whole, as a restore does before it changes anything.
    /// </summary>
    /// <param name="target">What it is a backup of.</param>
    /// <param name="folder">Its folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task; it fails when the backup would not restore.</returns>
    Task VerifyAsync(BackupTarget target, string folder, CancellationToken cancellationToken);
}
