using ODC.SharedKernel.Auditing;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// How far the walk through the stored files of one kind has come (<see cref="OrphanSweep"/>): the next round goes on after
/// this file, also in another process. There is a row only while a walk is unfinished. Technical state: left out of the
/// audit's record of changes.
/// </summary>
[AuditIgnore]
public sealed class StorageSweepCursor
{
    /// <summary>
    /// Maximum length of <see cref="Kind"/>.
    /// </summary>
    public const int KindMaxLength = 32;

    /// <summary>
    /// Maximum length of <see cref="LastKey"/>.
    /// </summary>
    public const int LastKeyMaxLength = 128;

#pragma warning disable S1144 // Entity Framework builds and reads the row; the sweep writes it by one statement.
    /// <summary>
    /// Initializes a new instance of the <see cref="StorageSweepCursor"/> class for EF Core (the sweep writes the row itself).
    /// </summary>
    private StorageSweepCursor()
    {
        Kind = string.Empty;
        LastKey = string.Empty;
    }

    /// <summary>
    /// Gets the kind of the files: a storage category, or <c>media</c>.
    /// </summary>
    public string Kind { get; private set; }

    /// <summary>
    /// Gets the last file the walk has dealt with.
    /// </summary>
    public string LastKey { get; private set; }

    /// <summary>
    /// Gets when the walk came there.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; private set; }
#pragma warning restore S1144
}
