using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Walks through the stored files of one kind and deletes those no row names: of a request that died between storing the file
/// and saving its row, and those whose deletion failed after their row was gone. Everything that sweeps the storage goes
/// through it: the private files of every category (<see cref="StoredFileOrphanService"/>) and the images
/// (<see cref="Media.MediaCleanupService"/>).
/// </summary>
/// <remarks>
/// <para>
/// A file is written before its row is saved, by the same request, so one that is an hour old and has no row never gets one.
/// It is still kept for a month (<see cref="Grace"/>; a module names another time for files that can be made again:
/// <see cref="IStoredFileReferences.GraceOf"/>), and nothing is swept before the trail of its database was verified
/// whole (<see cref="Auditing.AuditTrails.IsFoundWhole"/>): a database put back to an earlier moment does not know the files
/// written since, which may be the only copies of documents people signed (review R5-E02). The columns that may name a file are asked in one snapshot of the database, or a key moved
/// from one row to another between two reads would be seen in neither.
/// </para>
/// <para>
/// A round looks at a bounded number of files and remembers where it stopped (<see cref="StorageSweepCursor"/>), so
/// successive rounds go through a storage of any size; a walk that reached the end begins anew with the next round.
/// </para>
/// <para>
/// The work is not in a transaction: deleting many files of an object storage takes longer than an idle transaction may last.
/// The lock belongs to the session; were the connection lost, two processes might sweep at once, which deletes nothing more.
/// </para>
/// </remarks>
/// <param name="metrics">Counts the deleted files.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class OrphanSweep(OdcMetrics metrics, TimeProvider timeProvider, ILogger<OrphanSweep> logger)
{
    /// <summary>
    /// The first half of the advisory lock of a walk, the second is the hash of its kind, so two processes never walk through
    /// the same files together: "ORPH".
    /// </summary>
    internal const int LockClass = 0x4F52_5048;

    /// <summary>
    /// The most files one round tries to delete (the next one goes on).
    /// </summary>
    internal const int MaxDeletions = 1000;

    /// <summary>
    /// How old a file without a row must be: time enough to notice that the database is older than the files.
    /// </summary>
    internal static readonly TimeSpan Grace = TimeSpan.FromDays(30);

    /// <summary>
    /// How many files are looked up at once.
    /// </summary>
    private const int Batch = 500;

    /// <summary>
    /// How many deletions may fail one after another before the round ends: the storage is in trouble, not one file.
    /// </summary>
    private const int MaxFailures = 5;

    /// <summary>
    /// Gets or sets how many files one round looks at (the tests lower it).
    /// </summary>
    internal int MaxExamined { get; set; } = 20_000;

    /// <summary>
    /// Runs one round. Another process walking through the same files meanwhile makes this one do nothing.
    /// </summary>
    /// <param name="db">The database of the rows, of the cursor and of the lock.</param>
    /// <param name="files">The files.</param>
    /// <param name="owner">Whose they are, for the log: an organization's code or <c>platform</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    public async Task<int> RunAsync(DbContext db, SweptFiles files, string owner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(files);
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockClass}, hashtext({files.Kind})) AS \"Value\"").SingleAsync(cancellationToken))
            {
                return 0;
            }

            var deleted = new Tally();
            try
            {
                await WalkAsync(db, files, deleted, cancellationToken);
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockClass}, hashtext({files.Kind}))", CancellationToken.None);

                // Also of a round that failed on its way: what is deleted is deleted.
                if (deleted.Count > 0)
                {
                    LogDeleted(logger, deleted.Count, files.Kind, owner);
                    metrics.RecordOrphans(files.Kind, deleted.Count);
                }
            }

            return deleted.Count;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Remembers where the next round goes on.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="kind">The kind of the files.</param>
    /// <param name="key">The last file dealt with.</param>
    /// <param name="now">The time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static Task<int> RememberAsync(DbContext db, string kind, string key, DateTimeOffset now, CancellationToken cancellationToken)
        => db.Database.ExecuteSqlAsync(
            $"INSERT INTO storage_sweeps (kind, last_key, updated_at) VALUES ({kind}, {key}, {now}) ON CONFLICT (kind) DO UPDATE SET last_key = excluded.last_key, updated_at = excluded.updated_at",
            cancellationToken);

    /// <summary>
    /// Logs the files a round deleted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    /// <param name="kind">Their kind.</param>
    /// <param name="owner">Whose they were.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} stored files of the kind {Kind} that no row named ({Owner})")]
    private static partial void LogDeleted(ILogger logger, int count, string kind, string owner);

    /// <summary>
    /// Logs a stored file that could not be deleted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="storageKey">Its storage key.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored file {StorageKey} of the kind {Kind}, which no row names, could not be deleted; the next walk tries again")]
    private static partial void LogNotDeleted(ILogger logger, Exception exception, string kind, string storageKey);

    /// <summary>
    /// Goes through the files under the lock, from where the last round stopped.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="files">The files.</param>
    /// <param name="tally">Counts what is deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task WalkAsync(DbContext db, SweptFiles files, Tally tally, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var kind = files.Kind;
        await files.Prepare(now, cancellationToken);
        var start = await db.Set<StorageSweepCursor>().AsNoTracking().Where(c => c.Kind == kind).Select(static c => c.LastKey).SingleOrDefaultAsync(cancellationToken);
        var examined = 0;
        var old = new List<string>(Batch);
        await foreach (var file in files.List(start, cancellationToken).WithCancellation(cancellationToken))
        {
            examined++;
            if (file.WrittenAt < now - files.Grace)
            {
                old.Add(file.StorageKey);
            }

            if (old.Count < Batch && examined < MaxExamined)
            {
                continue;
            }

            var stoppedAt = await DeleteUnnamedAsync(db, files, old, tally, cancellationToken);
            await RememberAsync(db, kind, stoppedAt ?? file.StorageKey, now, cancellationToken);
            if (stoppedAt is not null || examined >= MaxExamined)
            {
                return;
            }

            old.Clear();
        }

        if (await DeleteUnnamedAsync(db, files, old, tally, cancellationToken) is { } last)
        {
            await RememberAsync(db, kind, last, now, cancellationToken);
            return;
        }

        // The end: the next round begins anew and sees what was too young, or could not be deleted, this time.
        await db.Set<StorageSweepCursor>().Where(c => c.Kind == kind).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes those of some files that no row names. One that cannot be deleted keeps none of the others.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="files">The files of the kind.</param>
    /// <param name="keys">The files to look up, in their order.</param>
    /// <param name="tally">Counts what is deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last file dealt with when the round is to end there, else <see langword="null"/>.</returns>
    private async Task<string?> DeleteUnnamedAsync(DbContext db, SweptFiles files, List<string> keys, Tally tally, CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
        {
            return null;
        }

        var named = await ModelRules.InSnapshotAsync(db, token => files.FindNamed(keys, token), cancellationToken);
        foreach (var key in keys.Where(key => !named.Contains(key)))
        {
            try
            {
                await files.Delete(key, cancellationToken);
                tally.Count++;
                tally.FailedInARow = 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogNotDeleted(logger, exception, files.Kind, key);
                tally.FailedInARow++;
            }

            tally.Tried++;
            if (tally.Tried >= MaxDeletions || tally.FailedInARow >= MaxFailures)
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>
    /// What a round has done so far.
    /// </summary>
    private sealed class Tally
    {
        /// <summary>Gets or sets how many files were deleted.</summary>
        public int Count { get; set; }

        /// <summary>Gets or sets how many deletions were tried.</summary>
        public int Tried { get; set; }

        /// <summary>Gets or sets how many of the last ones failed.</summary>
        public int FailedInARow { get; set; }
    }
}
