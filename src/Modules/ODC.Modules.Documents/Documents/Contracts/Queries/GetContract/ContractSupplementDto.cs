namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// A supplementary agreement.
/// </summary>
/// <param name="Id">Its document.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title.</param>
public sealed record ContractSupplementDto(Guid Id, string? RegistrationNumber, string Title);
