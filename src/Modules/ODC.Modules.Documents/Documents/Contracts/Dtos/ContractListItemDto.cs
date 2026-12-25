using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Dtos;

/// <summary>
/// A row of the register of contracts.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">The registration number of the document.</param>
/// <param name="Title">The title of the document.</param>
/// <param name="Number">The number the parties gave the contract.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Counterparties">The names of the counterparties.</param>
/// <param name="Amount">The amount, if the contract has one.</param>
/// <param name="Currency">The currency of the amount.</param>
/// <param name="IncludesVat">Whether the amount includes VAT.</param>
/// <param name="SignedOn">The day it was concluded.</param>
/// <param name="StartsOn">The first day.</param>
/// <param name="EndsOn">The last day (none: indefinite).</param>
/// <param name="Prolongation">What becomes of it after the last day.</param>
/// <param name="NoticeOn">The last day to refuse the automatic prolongation.</param>
/// <param name="State">The state.</param>
/// <param name="Disagreements">Whether the parties disagree on it, as far as the protocols the user sees tell.</param>
/// <param name="Responsible">The responsible person.</param>
/// <param name="Unit">The responsible unit, else that of the document.</param>
public sealed record ContractListItemDto(
    Guid DocumentId,
    string? RegistrationNumber,
    string Title,
    string? Number,
    string Subject,
    IReadOnlyList<string> Counterparties,
    decimal? Amount,
    string? Currency,
    bool IncludesVat,
    DateOnly? SignedOn,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    ContractProlongation Prolongation,
    DateOnly? NoticeOn,
    ContractState State,
    ContractDisagreementState Disagreements,
    UserRefDto? Responsible,
    string Unit);
