namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a finished restore of the platform did.
/// </summary>
/// <param name="BackupCreatedAt">When the backup was begun.</param>
/// <param name="Aside">Where the platform's files that were there before are (none: there were none).</param>
/// <param name="DeletionsCancelled">The codes of the organizations whose deletion the backup had decided: they are suspended
/// again (review R5-C02).</param>
/// <param name="ErasedAgain">How many accounts erased since the backup were erased again (review R5-C03).</param>
/// <param name="ErasuresKnown">Whether the record of the erasures was there: else whoever was erased since the backup has
/// their data back.</param>
/// <param name="ErasuresRefused">How many lines of that record are damaged or not sealed by this installation.</param>
public sealed record PlatformRestoreOutcome(
    DateTimeOffset BackupCreatedAt,
    string? Aside,
    IReadOnlyList<string> DeletionsCancelled,
    int ErasedAgain,
    bool ErasuresKnown,
    int ErasuresRefused);
