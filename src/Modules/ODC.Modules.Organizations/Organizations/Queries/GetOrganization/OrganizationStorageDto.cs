namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// The database and the files of an organization.
/// </summary>
/// <param name="DatabaseName">The name of its database.</param>
/// <param name="DatabaseSize">The size of its database in bytes, or <see langword="null"/> when unknown.</param>
/// <param name="SchemaVersion">The last migration of its database.</param>
/// <param name="IsCurrent">Whether its database has the latest schema.</param>
/// <param name="MigratedAt">When its database was last migrated.</param>
/// <param name="OwnRoles">Whether its database has PostgreSQL roles of its own.</param>
/// <param name="FileSize">The size of its files in bytes (encrypted).</param>
/// <param name="FileCount">How many files it keeps.</param>
public sealed record OrganizationStorageDto(
    string DatabaseName,
    long? DatabaseSize,
    string? SchemaVersion,
    bool IsCurrent,
    DateTimeOffset? MigratedAt,
    bool OwnRoles,
    long FileSize,
    int FileCount);
