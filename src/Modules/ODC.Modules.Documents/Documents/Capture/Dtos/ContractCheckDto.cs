using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// A document compared with the contract it is linked to, by the values people entered and never by the text.
/// </summary>
/// <param name="ContractId">The contract.</param>
/// <param name="Number">Its registration number.</param>
/// <param name="Title">Its title.</param>
/// <param name="Amount">What the comparison of the amounts came to.</param>
/// <param name="ContractAmount">The amount of the contract, when it was compared.</param>
/// <param name="Total">The amount of this document with the others of its kind linked to the contract, among those the reader sees.</param>
/// <param name="Currency">The currency of both.</param>
/// <param name="Counterparty">Whether the contract names a counterparty of the document.</param>
public sealed record ContractCheckDto(
    Guid ContractId,
    string? Number,
    string Title,
    ContractAmountOutcome Amount,
    decimal? ContractAmount,
    decimal? Total,
    string? Currency,
    ContractPartyOutcome Counterparty);
