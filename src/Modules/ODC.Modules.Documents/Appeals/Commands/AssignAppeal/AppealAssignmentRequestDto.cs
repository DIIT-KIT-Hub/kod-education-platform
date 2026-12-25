using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.AssignAppeal;

/// <summary>
/// Body of <c>PUT /api/v1/appeals/{id}/assignment</c>.
/// </summary>
/// <param name="UnitId">The unit that answers it.</param>
/// <param name="ExecutorId">Who carries it out, once that is known.</param>
/// <param name="IsControlled">Whether the work on it is watched.</param>
/// <param name="Note">What the person should know.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealAssignmentRequestDto(
    [Display(Name = "Відповідальний підрозділ")][Required] Guid? UnitId,
    Guid? ExecutorId,
    bool? IsControlled,
    [Display(Name = "Примітка")][MaxLength(Appeal.NoteMaxLength)] string? Note,
    [Display(Name = "Версія звернення")][Required] int? Revision);
