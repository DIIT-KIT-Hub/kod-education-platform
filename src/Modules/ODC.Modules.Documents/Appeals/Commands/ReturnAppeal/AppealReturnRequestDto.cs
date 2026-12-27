using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/return</c>.
/// </summary>
/// <param name="Reason">Why it was returned.</param>
/// <param name="Day">The day it was returned.</param>
/// <param name="Explanation">What the applicant was told: what is missing and how to correct it.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealReturnRequestDto(
    [Display(Name = "Чому повертаєте")][Required] AppealReturnReason? Reason,
    [Display(Name = "Коли повернули")][Required] DateOnly? Day,
    [Display(Name = "Роз'яснення заявнику")][Required][MaxLength(Appeal.NoteMaxLength)] string Explanation,
    [Display(Name = "Версія звернення")][Required] int? Revision);
