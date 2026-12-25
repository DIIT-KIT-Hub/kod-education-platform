namespace ODC.Modules.People.Contracts.Dtos;

/// <summary>
/// An account a connection keeps.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="Profile">What the connection may change of it, as it is now.</param>
/// <param name="CreatedAt">When the account was created.</param>
/// <param name="UpdatedAt">When it was last changed.</param>
/// <param name="Version">The version of the profile: another one after every change, whoever made it.</param>
public sealed record ProvisionedAccountDto(Guid Id, ProvisionedProfileDto Profile, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string Version);
