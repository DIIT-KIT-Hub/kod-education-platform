using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Removes the stored files of the signing tool that no row names: of a save that did not end in a kept file and of a kept file
/// deleted. The files of a row that stands are never removed, whatever became of the request that wrote it (review R3-C04).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="quota">The reservations of the saves.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SignedFileCleanup(OrganizationDbContext db, SignedFileQuota quota, IFileStorage storage, ILogger<SignedFileCleanup> logger)
{
    /// <summary>
    /// The storage folder of the signing tool's files, and of nothing else (<see cref="SignedFileOrphans"/> relies on it).
    /// </summary>
    internal const string Category = "signed";

    /// <summary>
    /// Takes a save back that did not succeed as far as its request can tell: gives its space back and removes its files, unless
    /// the row was written after all (the connection or an interceptor failed after the commit). The save removes its
    /// reservation in the transaction that writes the row, so the reservation decides: whoever removes it here knows that the
    /// save was not committed and no longer can be, also when the server is still working on it. When the database does not
    /// answer, the files of an attempted save stay: a stray file is unreachable, a kept row without its files is broken.
    /// </summary>
    /// <param name="reservation">The reservation of the save.</param>
    /// <param name="attempted">The kept file whose save was attempted, or <see langword="null"/> when none was.</param>
    /// <param name="keys">The files stored for it.</param>
    /// <returns>Whether the file is kept after all.</returns>
    public async Task<bool> RevertAsync(SignedFileReservation reservation, Guid? attempted, IReadOnlyCollection<string> keys)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(keys);
        db.DiscardChanges();
        try
        {
            if (!await quota.ReleaseAsync(reservation) && attempted is { } id
                && await db.SignedFiles.AsNoTracking().AnyAsync(f => f.Id == id, CancellationToken.None))
            {
                return true;
            }
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException or RetryLimitExceededException)
        {
            // The reservation expires by itself.
            if (attempted is { } id)
            {
                LogUndecided(logger, exception, id, keys.Count);
                return false;
            }

            LogNotReleased(logger, exception);
        }

        await DeleteAsync(keys);
        return false;
    }

    /// <summary>
    /// Removes stored files no row names. One that cannot be removed keeps none of the others and fails nothing: what was
    /// decided about the row stands.
    /// </summary>
    /// <param name="keys">The files.</param>
    /// <returns>How many were removed.</returns>
    public async Task<int> DeleteAsync(IReadOnlyCollection<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var removed = 0;
        foreach (var key in keys)
        {
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
                removed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogNotDeleted(logger, exception, key);
            }
        }

        return removed;
    }

    /// <summary>
    /// Logs a save whose outcome the database did not tell.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="signedFileId">The identifier the kept file would have.</param>
    /// <param name="count">How many stored files stay.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Whether the signed file {SignedFileId} was saved is unknown; its {Count} stored files stay")]
    private static partial void LogUndecided(ILogger logger, Exception exception, Guid signedFileId, int count);

    /// <summary>
    /// Logs a reservation that stays until it expires.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The space reserved for a signed file was not given back; it is free once the reservation expires")]
    private static partial void LogNotReleased(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a stored file that could not be removed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="storageKey">Its storage key.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored file {StorageKey} of the signing tool, which no row names, could not be removed")]
    private static partial void LogNotDeleted(ILogger logger, Exception exception, string storageKey);
}
