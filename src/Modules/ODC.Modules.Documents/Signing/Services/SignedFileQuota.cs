using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The quotas of the files the signing tool keeps, held atomically (review R3-T03): a save reserves its bytes before it
/// reads, verifies or stores anything, in a transaction that holds the lock of the organization's signed files, so
/// the check of both quotas (the person's and the organization's) and the reservation are one step that parallel saves
/// take one after another. The kept files and the reservations under way count together; the saved
/// <see cref="SignedFile"/> replaces its reservation in the same save. Both sums read the sizes from the index of the
/// signed files by owner, which carries them (<c>INCLUDE (total_size)</c>, review R4-Q07): the person's sum reads their
/// entries of it, the organization's an index-only scan of that narrow index instead of every row. A counter kept in the
/// same transactions was weighed and left: every path that deletes a kept file (its owner, the retention after a
/// departure) would have to keep it, and the quotas themselves bound how many files there are.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="options">The signing settings.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignedFileQuota(OrganizationDbContext db, IOptions<SigningOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// The advisory lock of the signed files of an organization's database (each organization has a database of its
    /// own, so one key serves them all): "ODCSIGNF".
    /// </summary>
    internal const long LockKey = 0x4F44_4353_4947_4E46;

    /// <summary>
    /// How long a reservation counts when its save never ends (a crash between the reservation and the save).
    /// </summary>
    internal static readonly TimeSpan ReservationLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// Reserves the bytes of a save when both quotas allow them.
    /// </summary>
    /// <param name="ownerId">The person who saves.</param>
    /// <param name="size">The bytes the save will keep.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reservation (tracked by the context), or the refusal (409 <c>signed_files_quota</c>).</returns>
    public Task<Result<SignedFileReservation>> ReserveAsync(Guid ownerId, long size, CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(db, ct => ReserveInTransactionAsync(ownerId, size, ct), cancellationToken);

    /// <summary>
    /// Gives the bytes of a save that did not end in a kept file back.
    /// </summary>
    /// <param name="reservation">The reservation.</param>
    /// <returns>Whether the reservation still stood: a committed save has removed it.</returns>
    public async Task<bool> ReleaseAsync(SignedFileReservation reservation)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        db.Entry(reservation).State = EntityState.Detached;
        return await db.SignedFileReservations.Where(r => r.Id == reservation.Id).ExecuteDeleteAsync(CancellationToken.None) > 0;
    }

    /// <summary>
    /// The bytes a person keeps and holds in saves under way.
    /// </summary>
    /// <param name="ownerId">The person.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    public async Task<long> GetUsedAsync(Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var kept = await db.SignedFiles.AsNoTracking().Where(f => f.OwnerId == ownerId).SumAsync(static f => (long?)f.TotalSize, cancellationToken) ?? 0;
        var held = await db.SignedFileReservations.AsNoTracking().Where(r => r.OwnerId == ownerId && r.ExpiresAt > now).SumAsync(static r => (long?)r.Size, cancellationToken) ?? 0;
        return kept + held;
    }

    /// <summary>
    /// Checks the quotas and reserves under the lock (inside the transaction).
    /// </summary>
    /// <param name="ownerId">The person who saves.</param>
    /// <param name="size">The bytes the save will keep.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reservation, or the refusal.</returns>
    private async Task<Result<SignedFileReservation>> ReserveInTransactionAsync(Guid ownerId, long size, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockKey})", cancellationToken);
        var settings = options.Value.SignedFiles;
        var now = timeProvider.GetUtcNow();
        await db.SignedFileReservations.Where(r => r.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        if (await GetUsedAsync(ownerId, now, cancellationToken) + size > settings.PersonQuota())
        {
            return Error.Conflict(
                Texts.T("Місце для Ваших підписаних файлів вичерпано ({0} МБ). Видаліть непотрібні файли й спробуйте ще раз.", settings.PersonQuotaMegabytes),
                "signed_files_quota");
        }

        var kept = await db.SignedFiles.AsNoTracking().SumAsync(static f => (long?)f.TotalSize, cancellationToken) ?? 0;
        var held = await db.SignedFileReservations.AsNoTracking().SumAsync(static r => (long?)r.Size, cancellationToken) ?? 0;
        if (kept + held + size > settings.OrganizationQuota())
        {
            return Error.Conflict(Texts.T("Місце для підписаних файлів організації вичерпано. Зверніться до адміністратора."), "signed_files_quota");
        }

        var reservation = new SignedFileReservation(ownerId, size, now + ReservationLifetime);
        db.SignedFileReservations.Add(reservation);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // The execution strategy may run this again: the row of the failed attempt must not be saved with the next one.
            db.Entry(reservation).State = EntityState.Detached;
            throw;
        }

        return reservation;
    }
}
