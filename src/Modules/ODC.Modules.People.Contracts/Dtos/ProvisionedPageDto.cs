namespace ODC.Modules.People.Contracts.Dtos;

/// <summary>
/// A page of the accounts of a connection.
/// </summary>
/// <param name="Items">The accounts of the page.</param>
/// <param name="Total">How many there are in all.</param>
public sealed record ProvisionedPageDto(IReadOnlyList<ProvisionedAccountDto> Items, int Total);
