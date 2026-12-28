namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a backup of the platform wrote.
/// </summary>
/// <param name="Folder">The backup folder.</param>
/// <param name="UnreadableFiles">The platform's files that do not read with the keys in the backup (review R5-C04): they are
/// in it as they were, and a restore would bring them back as unreadable. One that could not be read at all is named with
/// the reason (review R5-D07).</param>
public sealed record PlatformBackupOutcome(string Folder, IReadOnlyList<string> UnreadableFiles);
