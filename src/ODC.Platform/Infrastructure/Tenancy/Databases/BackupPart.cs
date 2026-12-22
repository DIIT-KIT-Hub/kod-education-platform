namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// A file of a backup as its manifest lists it (audit finding DB-10).
/// </summary>
/// <param name="Name">The file's name in the backup folder.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Sha256">The SHA-256 of its bytes (hexadecimal, lower case).</param>
public sealed record BackupPart(string Name, long Size, string Sha256);
