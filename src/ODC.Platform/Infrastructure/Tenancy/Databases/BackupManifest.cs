namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a backup holds.
/// </summary>
/// <param name="Format">The version of the backup format (2: with the file key).</param>
/// <param name="OrganizationId">The organization.</param>
/// <param name="Code">Its code then.</param>
/// <param name="Name">Its name then.</param>
/// <param name="DatabaseName">Its database.</param>
/// <param name="SchemaVersion">The last migration of the database.</param>
/// <param name="CreatedAt">When the backup was made.</param>
/// <param name="FileKey">The key the backup is encrypted with, as the registry keeps it (encrypted with the
/// installation's Data Protection keys): once the organization is deleted its registry row is gone, and only this copy
/// lets the installation open the backup again.</param>
public sealed record BackupManifest(int Format, Guid OrganizationId, string Code, string Name, string DatabaseName, string? SchemaVersion, DateTimeOffset CreatedAt, string? FileKey = null);
