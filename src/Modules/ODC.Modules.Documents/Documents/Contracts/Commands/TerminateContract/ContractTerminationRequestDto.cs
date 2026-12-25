using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/contract/termination</c>.
/// </summary>
/// <param name="Day">The day the contract ended.</param>
/// <param name="Reason">Why.</param>
/// <param name="ShownChangedAt">When the card the person was shown had been changed last (<c>changedAt</c>).</param>
public sealed record ContractTerminationRequestDto(
    [Display(Name = "Дата розірвання")][Required] DateOnly? Day,
    [Display(Name = "Причина розірвання")][Required][MaxLength(ContractTerms.ReasonMaxLength)] string Reason,
    [Display(Name = "Час зміни умов")][Required] DateTimeOffset? ShownChangedAt);
