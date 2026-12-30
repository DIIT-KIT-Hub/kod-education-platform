using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.CloseAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/closing</c>.
/// </summary>
/// <param name="Outcome">What came of it.</param>
/// <param name="AnsweredOn">The day of an answer given without a document of the cabinet.</param>
/// <param name="Note">How the answer was given; required without a document.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
/// <param name="AnsweredTime">The Kyiv time of an answer given without a document; an urgent request needs it, since its deadline is counted in hours.</param>
public sealed record AppealClosingRequestDto(
    [Display(Name = "Підсумок розгляду")][Required] AppealOutcome? Outcome,
    DateOnly? AnsweredOn,
    [Display(Name = "Примітка")][MaxLength(Appeal.NoteMaxLength)] string? Note,
    [Display(Name = "Версія звернення")][Required] int? Revision,
    TimeOnly? AnsweredTime = null);
