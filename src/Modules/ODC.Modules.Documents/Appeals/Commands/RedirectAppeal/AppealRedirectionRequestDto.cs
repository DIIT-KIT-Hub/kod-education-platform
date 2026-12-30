using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/redirection</c>.
/// </summary>
/// <param name="Addressee">The body it was sent on to.</param>
/// <param name="Day">The day it was sent on.</param>
/// <param name="InformedOn">The day the applicant was told.</param>
/// <param name="Note">Why the matter is not the organization's.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
/// <param name="Time">The Kyiv time it was sent on; an urgent request needs it, since its deadline is counted in hours.</param>
public sealed record AppealRedirectionRequestDto(
    [Display(Name = "Кому переслано")][Required][MaxLength(Appeal.BodyMaxLength)] string Addressee,
    [Display(Name = "День пересилання")][Required] DateOnly? Day,
    [Display(Name = "День, коли повідомили заявника")][Required] DateOnly? InformedOn,
    [Display(Name = "Чому це питання не ваше")][Required][MaxLength(Appeal.NoteMaxLength)] string Note,
    [Display(Name = "Версія звернення")][Required] int? Revision,
    TimeOnly? Time = null);
