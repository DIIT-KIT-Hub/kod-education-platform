using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/reopening</c>.
/// </summary>
/// <param name="Reason">Why it goes back to work.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealReopeningRequestDto(
    [Display(Name = "Причина повернення")][Required][MaxLength(Appeal.NoteMaxLength)] string Reason,
    [Display(Name = "Версія звернення")][Required] int? Revision);
