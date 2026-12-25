using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// A person a resolution is given to.
/// </summary>
/// <param name="UserId">The person.</param>
/// <param name="Part">What is asked of them.</param>
public sealed record ResolutionPersonDto(
    [Display(Name = "Виконавець")][Required] Guid? UserId,
    [Display(Name = "Роль у дорученні")][Required] ResolutionPart? Part);
