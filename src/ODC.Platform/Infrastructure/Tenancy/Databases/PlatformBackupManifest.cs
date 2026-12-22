namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a backup of the platform holds (audit finding DB-06). The bytes of the file are signed with the installation's
/// certificate (<see cref="PlatformBackups.SignatureFile"/>).
/// </summary>
/// <param name="Format">The version of the backup format (<see cref="PlatformBackups.Format"/>).</param>
/// <param name="BackupId">The random identifier of the backup: its dump is encrypted for it.</param>
/// <param name="DatabaseName">The master database.</param>
/// <param name="SchemaVersion">The last migration of the master.</param>
/// <param name="CreatedAt">When the backup was begun.</param>
/// <param name="Key">The random key of the dump, encrypted for the certificate (RSA-OAEP with SHA-256, base64).</param>
/// <param name="Certificate">The SHA-256 fingerprint of the certificate that encrypted the key and signed the manifest: it
/// says which one to look for, nothing is trusted by it.</param>
/// <param name="Parts">The files of the backup.</param>
public sealed record PlatformBackupManifest(
    int Format,
    Guid BackupId,
    string DatabaseName,
    string? SchemaVersion,
    DateTimeOffset CreatedAt,
    string Key,
    string Certificate,
    IReadOnlyList<BackupPart> Parts);
