using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Commands.ReportResolution;

/// <summary>
/// Body of <c>POST /api/v1/resolutions/{id}/reports</c>.
/// </summary>
/// <param name="UserId">Whose part it is about: the user, or the colleague they stand in for.</param>
/// <param name="Text">What was done.</param>
/// <param name="DocumentIds">The documents that answer the resolution.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
public sealed record ResolutionReportRequestDto(
    [Display(Name = "Виконавець")][Required] Guid? UserId,
    [Display(Name = "Звіт про виконання")][Required][MaxLength(ResolutionAssignee.ReportMaxLength)] string Text,
    [Display(Name = "Документи до звіту")][MaxLength(ResolutionAnswer.MaxPerReport)] IReadOnlyList<Guid>? DocumentIds,
    [Display(Name = "Версія доручення")][Required] int? Revision);
