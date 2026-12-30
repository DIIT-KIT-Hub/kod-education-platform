using System.ComponentModel.DataAnnotations;
using ODC.Modules.People.Structure.Units.Dtos;

namespace ODC.Modules.People.Structure.Units.Commands.UpdateUnit;

/// <summary>
/// Updates an organization or a unit.
/// </summary>
/// <param name="Code">The unique code.</param>
/// <param name="Name">The name.</param>
/// <param name="ShortName">The abbreviation.</param>
/// <param name="TypeId">The unit type identifier.</param>
/// <param name="ParentId">The parent unit, <see langword="null"/> for a top-level organization.</param>
/// <param name="SortOrder">The display order among siblings.</param>
/// <param name="IsActive">Whether the unit is active; required, so a form without it deactivates nothing.</param>
/// <param name="Revision">The revision of the unit the change was made from.</param>
/// <param name="Edrpou">The code of an organization in the state register (ЄДРПОУ): left out, it stays as it is; blank, it is
/// removed.</param>
public sealed record UpdateUnitRequestDto(
    string Code,
    string Name,
    string? ShortName,
    Guid TypeId,
    Guid? ParentId,
    int SortOrder,
    bool? IsActive,
    [Display(Name = "Версія запису")][Required] string? Revision,
    string? Edrpou = null) : UnitFormDto(Code, Name, ShortName, TypeId, ParentId, SortOrder, IsActive, Edrpou);
