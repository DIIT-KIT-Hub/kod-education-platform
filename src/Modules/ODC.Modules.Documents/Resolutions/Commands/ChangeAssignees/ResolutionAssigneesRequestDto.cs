using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;

/// <summary>
/// Body of <c>PUT /api/v1/resolutions/{id}/assignees</c>.
/// </summary>
/// <param name="Assignees">The people from now on: exactly one responsible.</param>
/// <param name="Revision">The revision of the resolution that was shown.</param>
public sealed record ResolutionAssigneesRequestDto(
    [Display(Name = "Виконавці")][Required][MaxLength(Resolution.MaxAssignees)] IReadOnlyList<ResolutionPersonDto> Assignees,
    [Display(Name = "Версія доручення")][Required] int? Revision);
