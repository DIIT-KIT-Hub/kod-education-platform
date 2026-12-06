namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// A person of an organization.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="FullName">The full name.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="PhotoId">The profile photo.</param>
/// <param name="Position">The primary position there (unknown while its database cannot be read).</param>
/// <param name="Unit">The unit of that position.</param>
/// <param name="IsActive">Whether the account is active.</param>
/// <param name="AwaitsActivation">Whether the account waits for its owner to activate it.</param>
/// <param name="LastSignInAt">The last sign-in.</param>
public sealed record OrganizationPersonDto(
    Guid Id,
    string FullName,
    string Email,
    Guid? PhotoId,
    string? Position,
    string? Unit,
    bool IsActive,
    bool AwaitsActivation,
    DateTimeOffset? LastSignInAt);
