using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Deadlines.Domain;

namespace ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;

/// <summary>
/// Body of <c>PUT /api/v1/documents/{id}/deadline</c>.
/// </summary>
/// <param name="Day">The new last day, in Kyiv time.</param>
/// <param name="Reason">Why the deadline is moved: the participants are told it.</param>
/// <param name="SubmittedAt">When the document the person was shown had been sent (<c>submittedAt</c> of its card).</param>
/// <param name="Stage">The current stage as the person was shown it (<c>number</c> of the stage).</param>
public sealed record DeadlineRequestDto(
    [Display(Name = "Новий строк")][Required] DateOnly? Day,
    [Display(Name = "Причина перенесення строку")][Required][MaxLength(DocumentDeadlineChange.ReasonMaxLength)] string Reason,
    [Display(Name = "Час надсилання документа")][Required] DateTimeOffset? SubmittedAt,
    [Display(Name = "Етап маршруту")][Required] int? Stage);
