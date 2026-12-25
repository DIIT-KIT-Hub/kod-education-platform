using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/acquaintance/rounds</c>.
/// </summary>
/// <param name="Recipients">What the people are chosen by.</param>
/// <param name="DueDay">The last day in Kyiv time, if there is one.</param>
/// <param name="Note">What they are told.</param>
/// <param name="RequiresSignature">Whether they sign the acknowledgement with a qualified signature.</param>
public sealed record StartAcquaintanceRequestDto(
    [Display(Name = "Отримувачі")][Required][MinLength(1)][MaxLength(AcquaintanceRecipientDto.MaxChoices)] IReadOnlyList<AcquaintanceRecipientDto> Recipients,
    [Display(Name = "Строк ознайомлення")] DateOnly? DueDay = null,
    [Display(Name = "Примітка")][MaxLength(AcquaintanceRound.NoteMaxLength)] string? Note = null,
    [Display(Name = "Під підпис")] bool? RequiresSignature = null);
