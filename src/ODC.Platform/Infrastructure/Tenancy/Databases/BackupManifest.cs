namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a backup of an organization holds. The bytes of the file are authenticated by the seal beside it
/// (<see cref="OrganizationBackups.SealFile"/>, audit finding DB-10).
/// </summary>
/// <param name="Format">The version of the backup format (3: one identifier for the whole backup, its parts listed with
/// their digests, the manifest sealed; <see cref="OrganizationBackups.Format"/>).</param>
/// <param name="BackupId">The random identifier of the backup: its dump is encrypted for it and the seal's key derived
/// with it.</param>
/// <param name="OrganizationId">The organization.</param>
/// <param name="Code">Its code then.</param>
/// <param name="Name">Its name then.</param>
/// <param name="DatabaseName">Its database.</param>
/// <param name="SchemaVersion">The last migration of the database.</param>
/// <param name="CreatedAt">When the backup was begun (its dump holds everything committed before).</param>
/// <param name="FileKey">The key the backup is encrypted and sealed with, as the registry keeps it (encrypted with the
/// installation's Data Protection keys): once the organization's key was changed or the organization deleted, the
/// registry no longer holds it, and only this copy keeps the backup readable by the installation's keys. There is no
/// operator command that restores the backup of a deleted organization (<c>restore</c> needs a suspended organization of
/// the same identifier in the registry).</param>
/// <param name="PreviousFileKey">The organization's previous key while its files were being given a new one
/// (<see cref="Files.FileKeyRotation"/>): some files of the backup may still need it.</param>
/// <param name="Parts">The files of the backup.</param>
public sealed record BackupManifest(
    int Format,
    Guid BackupId,
    Guid OrganizationId,
    string Code,
    string Name,
    string DatabaseName,
    string? SchemaVersion,
    DateTimeOffset CreatedAt,
    string? FileKey,
    string? PreviousFileKey,
    IReadOnlyList<BackupPart> Parts);
