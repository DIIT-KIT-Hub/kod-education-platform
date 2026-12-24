namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The marker of a restore of the platform whose dump goes into the master database (<see cref="PlatformRestoreCompletion"/>):
/// what finishes it needs to know.
/// </summary>
/// <param name="Restore">The identifier of the restore: its entry in the platform's trail is written once.</param>
/// <param name="BackupId">The backup.</param>
/// <param name="BackupCreatedAt">When the backup was begun.</param>
/// <param name="DumpSha256">The SHA-256 of its encrypted dump.</param>
/// <param name="Aside">Where the platform's files that were there before are (none: there were none).</param>
internal sealed record PlatformRestoreMarker(Guid Restore, Guid BackupId, DateTimeOffset BackupCreatedAt, string DumpSha256, string? Aside);
