using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;

/// <summary>
/// Body of <c>PUT /api/v1/resolutions/{id}/due</c>.
/// </summary>
/// <param name="Day">The new last day, in Kyiv time, unless <paramref name="WorkingDays"/> gives it.</param>
/// <param name="Reason">Why it is moved: the people are told it.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
/// <param name="WorkingDays">The new last day as a number of working days from today, instead of <paramref name="Day"/>.</param>
public sealed record ResolutionDueRequestDto(
    [Display(Name = "Новий строк")] DateOnly? Day,
    [Display(Name = "Причина перенесення строку")][Required][MaxLength(ResolutionDueChange.ReasonMaxLength)] string Reason,
    [Display(Name = "Версія доручення")][Required] int? Revision,
    [Display(Name = "Кількість робочих днів")][Range(1, Resolution.MaxWorkingDays)] int? WorkingDays = null);
