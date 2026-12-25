using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/redirection</c>.
/// </summary>
/// <param name="Addressee">The body it was sent on to.</param>
/// <param name="Day">The day it was sent on.</param>
/// <param name="Note">What else is worth knowing.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealRedirectionRequestDto(
    [Display(Name = "Кому переслано")][Required][MaxLength(Appeal.BodyMaxLength)] string Addressee,
    [Display(Name = "День пересилання")][Required] DateOnly? Day,
    [Display(Name = "Примітка")][MaxLength(Appeal.NoteMaxLength)] string? Note,
    [Display(Name = "Версія звернення")][Required] int? Revision);
