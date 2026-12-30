using System.ComponentModel.DataAnnotations;
using ODC.Modules.People.Structure.UnitTypes.Dtos;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;

/// <summary>
/// Updates a unit type.
/// </summary>
/// <param name="Code">The unique code.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="Icon">The icon name.</param>
/// <param name="IsOrganization">Whether units of this type are organizations.</param>
/// <param name="SortOrder">The display order.</param>
/// <param name="Revision">The revision of the type the change was made from.</param>
public sealed record UpdateUnitTypeRequestDto(
    string Code,
    string Name,
    string? Description,
    string? Icon,
    bool? IsOrganization,
    int SortOrder,
    [Display(Name = "Версія запису")][Required] string? Revision) : UnitTypeFormDto(Code, Name, Description, Icon, IsOrganization, SortOrder);
