using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/contract/completion</c>.
/// </summary>
/// <param name="Day">The day the contract was carried out.</param>
/// <param name="ShownChangedAt">When the card the person was shown had been changed last (<c>changedAt</c>).</param>
/// <param name="Note">A note.</param>
public sealed record ContractCompletionRequestDto(
    [Display(Name = "Дата виконання")][Required] DateOnly? Day,
    [Display(Name = "Час зміни умов")][Required] DateTimeOffset? ShownChangedAt,
    [Display(Name = "Примітка")][MaxLength(ContractTerms.ReasonMaxLength)] string? Note = null);
