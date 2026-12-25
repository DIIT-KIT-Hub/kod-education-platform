using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Acquaintance.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/acquaintance/recipient-counts</c>.
/// </summary>
/// <param name="Recipients">What the people are chosen by.</param>
/// <param name="RequiresSignature">Whether they will sign the acknowledgement.</param>
public sealed record RecipientCountRequestDto(
    [Display(Name = "Отримувачі")][Required][MaxLength(AcquaintanceRecipientDto.MaxChoices)] IReadOnlyList<AcquaintanceRecipientDto> Recipients,
    [Display(Name = "Під підпис")] bool? RequiresSignature = null);
