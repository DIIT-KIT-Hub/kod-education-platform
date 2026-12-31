using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The space an upload holds: disposed once the rows that name its files are saved (they count from then on) or the upload
/// failed.
/// </summary>
/// <param name="db">The database of the reservation.</param>
/// <param name="reservation">The reservation (none for an upload without files).</param>
public sealed class StorageLease(DbContext db, Guid? reservation) : IAsyncDisposable
{
    /// <summary>
    /// Gets the reservation, for a holder that saves the rows in another unit of work than this one.
    /// </summary>
    public Guid? Reservation => reservation;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (reservation is not { } id)
        {
            return;
        }

        try
        {
            await db.Set<StorageReservation>().Where(r => r.Id == id).ExecuteDeleteAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            // The database is gone: the outcome of the upload is what matters, and the reservation stops counting at its time.
        }
    }
}
