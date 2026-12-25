namespace ODC.Modules.People.Contracts.Dtos;

/// <summary>
/// Which accounts of a connection are listed: all of them without a value.
/// </summary>
/// <param name="Email">Only the account with this whole address, in the cabinet's form.</param>
/// <param name="ExternalId">Only the account with this external identifier.</param>
public sealed record ProvisionedFilterDto(string? Email, string? ExternalId);
