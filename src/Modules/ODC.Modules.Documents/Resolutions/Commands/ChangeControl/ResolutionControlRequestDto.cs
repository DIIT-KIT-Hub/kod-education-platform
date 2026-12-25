using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeControl;

/// <summary>
/// Body of <c>PUT /api/v1/resolutions/{id}/control</c>.
/// </summary>
/// <param name="IsControlled">Whether the execution is watched from now on.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
public sealed record ResolutionControlRequestDto(
    [Display(Name = "Контроль виконання")][Required] bool? IsControlled,
    [Display(Name = "Версія доручення")][Required] int? Revision);
