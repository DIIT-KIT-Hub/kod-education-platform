using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The space an upload holds while its files are stored: written under a lock together with the check of the quotas
/// (<see cref="StorageQuota"/>), so parallel uploads can never take more than the quotas together, and given back once the
/// rows that name the files are saved or the upload failed. One a crash cut off counts until <see cref="ExpiresAt"/>.
/// Technical state: left out of the audit's record of changes.
/// </summary>
[AuditIgnore]
public sealed class StorageReservation : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StorageReservation"/> class.
    /// </summary>
    /// <param name="area">What the files belong to.</param>
    /// <param name="ownerId">The person who uploads.</param>
    /// <param name="size">The bytes of the upload.</param>
    /// <param name="expiresAt">When it stops counting.</param>
    public StorageReservation(StorageArea area, Guid ownerId, long size, DateTimeOffset expiresAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        Area = area;
        OwnerId = ownerId;
        Size = size;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StorageReservation"/> class for EF Core.
    /// </summary>
    private StorageReservation()
    {
    }

    /// <summary>
    /// Gets what the files belong to.
    /// </summary>
    public StorageArea Area { get; private set; }

    /// <summary>
    /// Gets the person who uploads (no foreign key: the row lives for the upload only, in either database).
    /// </summary>
    public Guid OwnerId { get; private set; }

    /// <summary>
    /// Gets the bytes of the upload.
    /// </summary>
    public long Size { get; private set; }

    /// <summary>
    /// Gets when it stops counting (an upload cut off by a crash).
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }
}
