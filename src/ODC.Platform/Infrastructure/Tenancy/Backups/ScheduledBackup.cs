namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// A folder of a scheduled backup whose manifest reads.
/// </summary>
/// <param name="Path">The folder.</param>
/// <param name="Name">Its name.</param>
/// <param name="MadeAt">When the backup was begun, by its manifest.</param>
internal sealed record ScheduledBackup(string Path, string Name, DateTimeOffset MadeAt);
