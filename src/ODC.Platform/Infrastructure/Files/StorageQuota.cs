using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The quotas of the files of chats, documents and requests, held atomically (audit RATE-01), like those of the signing
/// tool: an upload reserves its bytes before it stores anything, in a transaction that holds the lock of the area in the
/// database of its rows, so the check of both quotas (the person's and everybody's) and the reservation are one step that
/// parallel uploads take one after another. The kept files (<see cref="StoredSizes"/>) and the reservations under way count
/// together. A platform administrator is never refused.
/// </summary>
/// <param name="options">The quotas.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class StorageQuota(IOptions<StorageQuotaOptions> options, ICurrentUser currentUser, TimeProvider timeProvider)
{
    /// <summary>
    /// The code of a refusal (409).
    /// </summary>
    public const string ErrorCode = "storage_quota";

    /// <summary>
    /// The advisory lock of the quotas ("ODCSTOR" and the area in the last byte); every database has its own.
    /// </summary>
    private const long LockKey = 0x4F44_4353_544F_5200;

    /// <summary>
    /// How long a reservation counts when its upload never ends (a crash between the reservation and the save).
    /// </summary>
    private static readonly TimeSpan ReservationLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// Reserves the bytes of an upload when both quotas allow them.
    /// </summary>
    /// <param name="db">The database of the rows that will name the files.</param>
    /// <param name="kept">How the area adds up its files.</param>
    /// <param name="ownerId">The person who uploads.</param>
    /// <param name="size">The bytes of the upload (none: nothing is reserved or refused).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The space held (dispose it after the save), or the refusal (409 <c>storage_quota</c>).</returns>
    public async Task<Result<StorageLease>> ReserveAsync(DbContext db, StoredSizes kept, Guid ownerId, long size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(kept);
        if (size <= 0)
        {
            return new StorageLease(db, null);
        }

        return await ModelRules.InTransactionAsync<Result<StorageLease>>(
            db,
            async ct =>
            {
                if (await CheckAsync(db, kept, ownerId, size, size, ct) is { } refused)
                {
                    return refused;
                }

                var reservation = new StorageReservation(kept.Area, ownerId, size, timeProvider.GetUtcNow() + ReservationLifetime);
                db.Add(reservation);
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                finally
                {
                    // The lease deletes the row itself; an attempt that failed is made again with a new one.
                    db.Entry(reservation).State = EntityState.Detached;
                }

                return new StorageLease(db, reservation.Id);
            },
            cancellationToken);
    }

    /// <summary>
    /// Checks the quotas inside the caller's transaction, which then saves the rows that name the files: the lock is held
    /// to its end, so nothing needs to be reserved.
    /// </summary>
    /// <param name="db">The database of the rows (a transaction is open).</param>
    /// <param name="kept">How the area adds up its files.</param>
    /// <param name="ownerId">The person who keeps the files.</param>
    /// <param name="size">The bytes that become theirs (none: nothing is checked).</param>
    /// <param name="sizeForEveryone">The bytes the storage grows by (none for a file already kept).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAsync(DbContext db, StoredSizes kept, Guid ownerId, long size, long sizeForEveryone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(kept);
        if (size <= 0)
        {
            return null;
        }

        var area = kept.Area;
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockKey + (long)area})", cancellationToken);
        var now = timeProvider.GetUtcNow();
        var held = db.Set<StorageReservation>();

        // Only this area's: the lock is the area's, and two areas removing one another's rows could wait for each other.
        await held.Where(r => r.Area == area && r.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        // Everything is theirs to administer: a quota never stands in a platform administrator's way.
        if (currentUser.Has(Permissions.Administration.AllOrganizations))
        {
            return null;
        }

        var (person, everyone) = options.Value.Of(area);
        var mine = await kept.OfPerson(ownerId, cancellationToken)
            + (await held.AsNoTracking().Where(r => r.Area == area && r.OwnerId == ownerId).SumAsync(static r => (long?)r.Size, cancellationToken) ?? 0);
        if (mine + size > person)
        {
            return Error.Conflict(PersonText(area, person), ErrorCode);
        }

        if (sizeForEveryone <= 0)
        {
            return null;
        }

        var all = await kept.OfEveryone(cancellationToken)
            + (await held.AsNoTracking().Where(r => r.Area == area).SumAsync(static r => (long?)r.Size, cancellationToken) ?? 0);
        return all + sizeForEveryone > everyone ? Error.Conflict(EveryoneText(area), ErrorCode) : null;
    }

    /// <summary>
    /// Tells a person that their share is used up and what they can do.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <param name="quota">The bytes of the share.</param>
    /// <returns>The text.</returns>
    private static string PersonText(StorageArea area, long quota)
    {
        var megabytes = (quota / 1024 / 1024).ToString(CultureInfo.CurrentCulture);
        return area switch
        {
            StorageArea.Chats => Texts.T("Місце для Ваших файлів у чатах вичерпано ({0} МБ). Видаліть непотрібні повідомлення з файлами й спробуйте ще раз.", megabytes),
            StorageArea.Documents => Texts.T("Місце для файлів Ваших документів вичерпано ({0} МБ). Видаліть непотрібні чернетки або зверніться до адміністратора.", megabytes),
            StorageArea.Jobs => Texts.T("Місце для файлів Вашого імпорту та експорту вичерпано ({0} МБ). Видаліть підготовлені файли, які вже не потрібні, і спробуйте ще раз.", megabytes),
            _ => Texts.T("Місце для файлів Ваших звернень вичерпано ({0} МБ). Надішліть повідомлення без файлів.", megabytes),
        };
    }

    /// <summary>
    /// Tells a person that everybody's space is used up.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <returns>The text.</returns>
    private static string EveryoneText(StorageArea area) => area switch
    {
        StorageArea.Chats => Texts.T("Місце для файлів у чатах організації вичерпано. Зверніться до адміністратора."),
        StorageArea.Documents => Texts.T("Місце для файлів документів організації вичерпано. Зверніться до адміністратора."),
        StorageArea.Jobs => Texts.T("Місце для файлів імпорту та експорту організації вичерпано. Спробуйте пізніше: підготовлені файли видаляються самі."),
        _ => Texts.T("Місце для файлів звернень вичерпано. Надішліть повідомлення без файлів."),
    };
}
