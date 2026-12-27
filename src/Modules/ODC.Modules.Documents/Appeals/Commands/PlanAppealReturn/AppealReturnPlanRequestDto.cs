using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;

/// <summary>
/// Body of <c>PUT /api/v1/appeals/{id}/return-plan</c>.
/// </summary>
/// <param name="Reason">Why it is to be returned; nothing takes the mark off.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealReturnPlanRequestDto(
    [Display(Name = "Чому повертаєте")] AppealReturnReason? Reason,
    [Display(Name = "Версія звернення")][Required] int? Revision);
