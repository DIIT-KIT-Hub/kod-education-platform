namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The marker of a restore whose replacement is under way (<see cref="OrganizationBackups.RestoringSuffix"/>): what
/// finishes it needs to know.
/// </summary>
/// <param name="Organization">The organization.</param>
/// <param name="Backup">The backup folder being restored (for the log).</param>
/// <param name="Started">When the replacement began.</param>
/// <param name="Restore">The identifier of the restore: its entry in the platform's trail is written once.</param>
/// <param name="Announcement">The text of that entry (none in a marker an earlier version wrote).</param>
internal sealed record RestoreMarker(Guid Organization, string? Backup, DateTimeOffset Started, Guid Restore, string? Announcement);
