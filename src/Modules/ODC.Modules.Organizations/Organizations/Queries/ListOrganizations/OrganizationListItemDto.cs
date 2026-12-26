using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;

/// <summary>
/// An organization of the registry as the platform administrator sees it.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="ShortName">The abbreviation.</param>
/// <param name="State">The state.</param>
/// <param name="CreationStep">How far its creation has come while it is being created.</param>
/// <param name="DeleteAfter">When its decided deletion is carried out; nothing while it is not being deleted.</param>
/// <param name="DeletionFailedAt">When the last attempt to finish its deletion failed (the server tries again on its own);
/// nothing while none did. Why it failed is told on the organization's card alone.</param>
/// <param name="DatabaseName">The name of its database.</param>
/// <param name="SchemaVersion">The last migration of its database.</param>
/// <param name="IsCurrent">Whether its database has the latest schema (otherwise it answers no requests).</param>
/// <param name="MigratedAt">When its database was last migrated.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="MemberCount">How many people work there.</param>
/// <param name="OwnRoles">Whether its database has PostgreSQL roles of its own.</param>
public sealed record OrganizationListItemDto(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    OrganizationState State,
    OrganizationCreationStep? CreationStep,
    DateTimeOffset? DeleteAfter,
    DateTimeOffset? DeletionFailedAt,
    string DatabaseName,
    string? SchemaVersion,
    bool IsCurrent,
    DateTimeOffset? MigratedAt,
    DateTimeOffset CreatedAt,
    int MemberCount,
    bool OwnRoles);
