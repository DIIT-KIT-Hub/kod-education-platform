using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// The space a save of the file signing tool holds while it verifies and stores its files: written under a lock
/// together with the check of the quotas, so parallel saves can never take more than the quotas together, and replaced
/// by the <see cref="SignedFile"/> in the same save that adds it. A save that fails removes it; one a crash cut off counts
/// until <see cref="ExpiresAt"/>. Technical state: left out of the audit's record of changes.
/// </summary>
[AuditIgnore]
public sealed class SignedFileReservation : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFileReservation"/> class.
    /// </summary>
    /// <param name="ownerId">The person who saves.</param>
    /// <param name="size">The bytes the save will keep.</param>
    /// <param name="expiresAt">When it stops counting.</param>
    public SignedFileReservation(Guid ownerId, long size, DateTimeOffset expiresAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        OwnerId = ownerId;
        Size = size;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFileReservation"/> class for EF Core.
    /// </summary>
    private SignedFileReservation()
    {
    }

    /// <summary>
    /// Gets the person who saves.
    /// </summary>
    public Guid OwnerId { get; private set; }

    /// <summary>
    /// Gets the bytes the save will keep.
    /// </summary>
    public long Size { get; private set; }

    /// <summary>
    /// Gets when it stops counting (a save cut off by a crash).
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }
}
