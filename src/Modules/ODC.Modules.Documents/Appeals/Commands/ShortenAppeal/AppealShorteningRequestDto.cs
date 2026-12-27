using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/shortening</c>.
/// </summary>
/// <param name="DueOn">The new last day.</param>
/// <param name="Reason">Why it is shortened.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealShorteningRequestDto(
    [Display(Name = "Новий строк")][Required] DateOnly? DueOn,
    [Display(Name = "Причина скорочення")][Required][MaxLength(Appeal.NoteMaxLength)] string Reason,
    [Display(Name = "Версія звернення")][Required] int? Revision);
