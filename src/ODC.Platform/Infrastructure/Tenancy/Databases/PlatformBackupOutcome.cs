namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a backup of the platform wrote.
/// </summary>
/// <param name="Folder">The backup folder.</param>
/// <param name="UnreadableFiles">The platform's files no key in the backup opens (review R5-C04): they are in it as they
/// were, and a restore would bring them back as unreadable.</param>
public sealed record PlatformBackupOutcome(string Folder, IReadOnlyList<string> UnreadableFiles);
