using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/extension</c>.
/// </summary>
/// <param name="DueOn">The new last day.</param>
/// <param name="Reason">Why it is extended.</param>
/// <param name="InformedOn">The day the applicant was told: without it nothing is extended.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealExtensionRequestDto(
    [Display(Name = "Новий строк")][Required] DateOnly? DueOn,
    [Display(Name = "Причина продовження")][Required][MaxLength(Appeal.NoteMaxLength)] string Reason,
    [Display(Name = "День, коли повідомили заявника")][Required] DateOnly? InformedOn,
    [Display(Name = "Версія звернення")][Required] int? Revision);
