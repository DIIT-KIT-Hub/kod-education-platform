namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// A backup that was made.
/// </summary>
/// <param name="Folder">Its folder.</param>
/// <param name="UnreadableFiles">The files in it that do not read with the keys in it, each with the reason when it is not the key.</param>
public sealed record BackupResult(string Folder, IReadOnlyList<string> UnreadableFiles);
