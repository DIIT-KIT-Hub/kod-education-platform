namespace ODC.Modules.People.Contracts.Dtos;

/// <summary>
/// What an organization's identity system says of a person: everything a connection may change of an account.
/// </summary>
/// <param name="Email">The e-mail address in the cabinet's form (the sign-in name).</param>
/// <param name="LastName">The last name.</param>
/// <param name="FirstName">The first name.</param>
/// <param name="MiddleName">The patronymic.</param>
/// <param name="PhoneNumber">The phone number.</param>
/// <param name="ExternalId">The identifier of the person in the identity system.</param>
/// <param name="IsActive">Whether the person may sign in.</param>
public sealed record ProvisionedProfileDto(
    string Email,
    string LastName,
    string FirstName,
    string? MiddleName,
    string? PhoneNumber,
    string? ExternalId,
    bool IsActive);
