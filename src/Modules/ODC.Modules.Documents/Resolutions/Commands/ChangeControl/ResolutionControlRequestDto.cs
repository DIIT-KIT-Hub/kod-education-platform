using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeControl;

/// <summary>
/// Body of <c>PUT /api/v1/resolutions/{id}/control</c>.
/// </summary>
/// <param name="IsControlled">Whether the execution is watched from now on.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
/// <param name="Reason">Why; taking it off control must say it.</param>
public sealed record ResolutionControlRequestDto(
    [Display(Name = "Контроль виконання")][Required] bool? IsControlled,
    [Display(Name = "Версія доручення")][Required] int? Revision,
    [Display(Name = "Причина зняття з контролю")][MaxLength(ResolutionControlChange.ReasonMaxLength)] string? Reason = null);
