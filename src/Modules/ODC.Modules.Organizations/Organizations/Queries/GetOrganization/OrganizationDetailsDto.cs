using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// An organization as the platform administrator inspects it: the registry, its database and files, what it holds,
/// its administrators, its people and its latest events.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Code">The code (its address is <c>/o/{code}</c>).</param>
/// <param name="Name">The name.</param>
/// <param name="ShortName">The abbreviation.</param>
/// <param name="State">The state.</param>
/// <param name="CreationStep">How far its creation has come while it is being created (the page asks again until it
/// is active, or gone when the creation failed).</param>
/// <param name="DeleteAfter">When its decided deletion is carried out (until then it can be cancelled); nothing while it
/// is not being deleted.</param>
/// <param name="DeletionGraceDays">How many days pass between the decision to delete it and the deletion (0: at once).</param>
/// <param name="DeletionError">Why the last attempt to finish its deletion failed, without secrets; nothing while none
/// failed.</param>
/// <param name="DeletionFailedAt">When that attempt failed (the server tries again on its own).</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When the registry entry last changed (a rename, a suspension, new passwords).</param>
/// <param name="Storage">Its database and files.</param>
/// <param name="MemberCount">How many people hold a position there.</param>
/// <param name="GuestCount">How many people of other organizations take part there (signers, chat members).</param>
/// <param name="Content">What its database holds, or <see langword="null"/> when it cannot be read (not active, an
/// outdated schema, unreachable).</param>
/// <param name="Administrators">The people who manage its users (an administrator's role or the permission).</param>
/// <param name="People">Its people by name, at most 500 (the users page of the organization lists them all).</param>
/// <param name="RecentEvents">The latest entries of its audit trail and of the platform's trail about it.</param>
public sealed record OrganizationDetailsDto(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    OrganizationState State,
    OrganizationCreationStep? CreationStep,
    DateTimeOffset? DeleteAfter,
    int DeletionGraceDays,
    string? DeletionError,
    DateTimeOffset? DeletionFailedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    OrganizationStorageDto Storage,
    int MemberCount,
    int GuestCount,
    OrganizationContentDto? Content,
    List<OrganizationPersonDto> Administrators,
    List<OrganizationPersonDto> People,
    List<OrganizationEventDto> RecentEvents);
