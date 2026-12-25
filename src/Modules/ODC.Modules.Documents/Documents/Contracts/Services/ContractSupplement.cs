namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// A completed supplementary agreement whose terms were not carried over to the contract yet.
/// </summary>
/// <param name="Id">Its document.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="AuthorId">Its author.</param>
internal sealed record ContractSupplement(Guid Id, string? RegistrationNumber, string Title, Guid AuthorId);
