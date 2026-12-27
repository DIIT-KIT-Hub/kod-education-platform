using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/set-aside</c>.
/// </summary>
/// <param name="Reason">Why: a repeated appeal or a late complaint.</param>
/// <param name="PreviousAppealId">The closed appeal a repeated one repeats.</param>
/// <param name="DecidedBy">The head who decided it.</param>
/// <param name="DecidedOn">The day of the decision.</param>
/// <param name="InformedOn">The day the applicant was told.</param>
/// <param name="Explanation">What the applicant was told.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealSettingAsideRequestDto(
    [Display(Name = "Чому не розглядаєте")][Required] AppealSetAsideReason? Reason,
    [Display(Name = "Попереднє звернення")] Guid? PreviousAppealId,
    [Display(Name = "Хто вирішив не розглядати")][Required][MaxLength(Appeal.DecidedByMaxLength)] string DecidedBy,
    [Display(Name = "День рішення")][Required] DateOnly? DecidedOn,
    [Display(Name = "День, коли повідомили заявника")][Required] DateOnly? InformedOn,
    [Display(Name = "Пояснення")][Required][MaxLength(Appeal.NoteMaxLength)] string Explanation,
    [Display(Name = "Версія звернення")][Required] int? Revision);
