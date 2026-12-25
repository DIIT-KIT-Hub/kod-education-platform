using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Commands.ReturnReport;

/// <summary>
/// Body of <c>POST /api/v1/resolutions/{id}/reports/{userId}/return</c>.
/// </summary>
/// <param name="Reason">What is missing: the person is shown it.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
public sealed record ReportReturnRequestDto(
    [Display(Name = "Причина повернення")][Required][MaxLength(ResolutionAssignee.ReasonMaxLength)] string Reason,
    [Display(Name = "Версія доручення")][Required] int? Revision);
