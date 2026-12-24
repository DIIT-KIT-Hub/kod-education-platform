namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// A backup that was made.
/// </summary>
/// <param name="Folder">Its folder.</param>
/// <param name="UnreadableFiles">The files in it that no key in it opens.</param>
public sealed record BackupResult(string Folder, IReadOnlyList<string> UnreadableFiles);
