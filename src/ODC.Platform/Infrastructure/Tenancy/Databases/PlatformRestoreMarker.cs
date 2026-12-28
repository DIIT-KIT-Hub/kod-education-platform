namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The marker of a restore of the platform whose dump goes into the master database (<see cref="PlatformRestoreCompletion"/>):
/// what finishes it needs to know. It is written twice: before the dump goes in, without <paramref name="LoadedAt"/>, and
/// again once <c>pg_restore</c> returned (review R5-D06), so that a marker alone never says that a copy is in the master.
/// </summary>
/// <param name="Restore">The identifier of the restore: its entry in the platform's trail is written once.</param>
/// <param name="BackupId">The backup.</param>
/// <param name="BackupCreatedAt">When the backup was begun.</param>
/// <param name="DumpSha256">The SHA-256 of its encrypted dump.</param>
/// <param name="Aside">Where the platform's files that were there before are (none: there were none).</param>
/// <param name="LoadedAt">When the dump went into the master whole (none: it had not yet, as far as the marker knows; a
/// marker of an earlier version has none either).</param>
internal sealed record PlatformRestoreMarker(Guid Restore, Guid BackupId, DateTimeOffset BackupCreatedAt, string DumpSha256, string? Aside, DateTimeOffset? LoadedAt = null);
