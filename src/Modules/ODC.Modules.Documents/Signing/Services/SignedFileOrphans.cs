using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Deletes the stored files of the signing tool no row names: those of a save whose process died before its row was
/// written, of one whose outcome the database did not tell, and those a deletion could not remove
/// (<see cref="SignedFileCleanup"/> leaves both on purpose: a stray file is unreachable, a row without its files is broken).
/// </summary>
/// <remarks>
/// <para>
/// A reservation names no file, so the files of a save under way are told by their age. The sweep first removes the
/// reservations that are over: a save removes its reservation in the transaction that writes its row, so one whose
/// reservation is gone can no longer be committed. The saves left began within
/// <see cref="SignedFileQuota.ReservationLifetime"/>, and their files are younger than <see cref="Grace"/>, which is much
/// longer. A file older than that, without a row once those reservations are gone, never gets one.
/// </para>
/// <para>
/// The work is not in a transaction: deleting many files of an object storage takes longer than an idle transaction may last.
/// The lock belongs to the session; were the connection lost, two servers might sweep at once, which deletes nothing more.
/// </para>
/// </remarks>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="cleanup">Removes the stored files.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignedFileOrphans(OrganizationDbContext db, IFileStorage storage, SignedFileCleanup cleanup, TimeProvider timeProvider)
{
    /// <summary>
    /// The advisory lock of the sweep of an organization's database, so two servers never sweep it together:
    /// "ODCSIGNO".
    /// </summary>
    internal const long LockKey = 0x4F44_4353_4947_4E4F;

    /// <summary>
    /// The most files one sweep tries to delete (the next one goes on). How many it looks at has no bound: the storage lists
    /// them in no promised order, so a bound there would hide the rest for ever.
    /// </summary>
    internal const int MaxDeletions = 1000;

    /// <summary>
    /// How old a file without a row must be.
    /// </summary>
    internal static readonly TimeSpan Grace = TimeSpan.FromDays(1);

    /// <summary>
    /// How many files are looked up at once.
    /// </summary>
    private const int Batch = 500;

    /// <summary>
    /// Deletes the files no row names. Another server sweeping the same database meanwhile makes this one do nothing.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                return 0;
            }

            try
            {
                return await DeleteOrphansAsync(cancellationToken);
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Goes through the stored files under the lock.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> DeleteOrphansAsync(CancellationToken cancellationToken)
    {
        // Before any row is asked for: from here no save older than its reservation can add one.
        var now = timeProvider.GetUtcNow();
        await db.SignedFileReservations.Where(r => r.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        var tried = 0;
        var deleted = 0;
        await foreach (var keys in storage.ListWrittenBeforeAsync(SignedFileCleanup.Category, now - Grace, cancellationToken).Chunk(Batch).WithCancellation(cancellationToken))
        {
            var kept = await FindKeptAsync([.. keys], cancellationToken);
            var orphans = keys.Where(key => !kept.Contains(key)).Take(MaxDeletions - tried).ToList();
            deleted += await cleanup.DeleteAsync(orphans);
            tried += orphans.Count;
            if (tried >= MaxDeletions)
            {
                break;
            }
        }

        return deleted;
    }

    /// <summary>
    /// Finds the files the kept files name: a signature, or a signed file beside it.
    /// </summary>
    /// <param name="keys">The storage keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those that are named.</returns>
    private async Task<HashSet<string>> FindKeptAsync(List<string> keys, CancellationToken cancellationToken)
    {
        var kept = new HashSet<string>(StringComparer.Ordinal);
        kept.UnionWith(await db.SignedFiles.Where(f => keys.Contains(f.Signature.StorageKey)).Select(static f => f.Signature.StorageKey).ToListAsync(cancellationToken));
        kept.UnionWith(await db.Set<SignedFileOriginal>().Where(o => keys.Contains(o.File.StorageKey)).Select(static o => o.File.StorageKey).ToListAsync(cancellationToken));
        return kept;
    }
}
