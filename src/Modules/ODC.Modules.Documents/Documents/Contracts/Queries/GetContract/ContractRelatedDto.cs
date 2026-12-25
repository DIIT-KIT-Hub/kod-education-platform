using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// A document that belongs to a contract.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title as the user sees it.</param>
/// <param name="Kind">What it is to the contract.</param>
/// <param name="Status">Its state.</param>
/// <param name="CompletedAt">When it was signed or approved.</param>
public sealed record ContractRelatedDto(Guid Id, string? RegistrationNumber, string Title, DocumentLinkKind Kind, DocumentStatus Status, DateTimeOffset? CompletedAt);
