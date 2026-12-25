using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Substitution.Domain;

namespace ODC.Modules.Documents.Substitution.Commands.RecordAbsence;

/// <summary>
/// Body of <c>POST /api/v1/members/{memberId}/absences</c>.
/// </summary>
/// <param name="SubstituteId">Who acts for the person meanwhile.</param>
/// <param name="StartsOn">The first day, in Kyiv time.</param>
/// <param name="EndsOn">The last day (it belongs to the absence).</param>
/// <param name="Note">A note, if any.</param>
public sealed record AbsenceRequestDto(
    [Display(Name = "Заступник")][Required] Guid? SubstituteId,
    [Display(Name = "Перший день")][Required] DateOnly? StartsOn,
    [Display(Name = "Останній день")][Required] DateOnly? EndsOn,
    [Display(Name = "Примітка")][MaxLength(MemberAbsence.NoteMaxLength)] string? Note);
