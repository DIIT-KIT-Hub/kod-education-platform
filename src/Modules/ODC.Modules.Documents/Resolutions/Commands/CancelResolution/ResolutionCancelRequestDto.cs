using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Commands.CancelResolution;

/// <summary>
/// Body of <c>POST /api/v1/resolutions/{id}/cancellation</c>.
/// </summary>
/// <param name="Reason">Why, if that is said.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
public sealed record ResolutionCancelRequestDto(
    [Display(Name = "Причина скасування")][MaxLength(Resolution.ReasonMaxLength)] string? Reason,
    [Display(Name = "Версія доручення")][Required] int? Revision);
