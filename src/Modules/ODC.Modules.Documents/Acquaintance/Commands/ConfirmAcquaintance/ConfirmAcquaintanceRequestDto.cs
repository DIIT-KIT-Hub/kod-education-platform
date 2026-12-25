using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Acquaintance.Domain;

namespace ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/acquaintance</c>.
/// </summary>
/// <param name="RoundId">The round.</param>
/// <param name="FileSha256">The SHA-256 of the file the person was shown, in hexadecimal.</param>
public sealed record ConfirmAcquaintanceRequestDto(
    [Display(Name = "Ознайомлення")][Required] Guid? RoundId,
    [Display(Name = "Контрольна сума файлу")][Required][MaxLength(AcquaintanceEntry.Sha256Length)] string FileSha256);
