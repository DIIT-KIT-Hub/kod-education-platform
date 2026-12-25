using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// The terms of a contract.
/// </summary>
/// <param name="Number">The number the parties gave it.</param>
/// <param name="SignedOn">The day it was concluded.</param>
/// <param name="Subject">What it is about.</param>
/// <param name="Amount">The amount, if it has one.</param>
/// <param name="Currency">The currency of the amount.</param>
/// <param name="IncludesVat">Whether the amount includes VAT.</param>
/// <param name="StartsOn">The first day.</param>
/// <param name="EndsOn">The last day (none: indefinite).</param>
/// <param name="Prolongation">What becomes of it after the last day.</param>
/// <param name="ProlongationMonths">The period of an automatic prolongation.</param>
/// <param name="NoticeDays">How many days before the end the prolongation may be refused at the latest.</param>
/// <param name="NoticeOn">The last day to refuse it.</param>
/// <param name="Responsible">The responsible person.</param>
/// <param name="Unit">The responsible unit (none: that of the document).</param>
/// <param name="Notes">The notes; whoever sees the document only as a participant is told none.</param>
public sealed record ContractTermsDto(
    string? Number,
    DateOnly? SignedOn,
    string Subject,
    decimal? Amount,
    string? Currency,
    bool IncludesVat,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    ContractProlongation Prolongation,
    int? ProlongationMonths,
    int? NoticeDays,
    DateOnly? NoticeOn,
    UserRefDto? Responsible,
    UnitRefDto? Unit,
    string? Notes);
