using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.People.Structure.Units.Dtos;

/// <summary>
/// Creates or updates an organization or a unit.
/// </summary>
/// <param name="Code">The unique code.</param>
/// <param name="Name">The name.</param>
/// <param name="ShortName">The abbreviation.</param>
/// <param name="TypeId">The unit type identifier.</param>
/// <param name="ParentId">The parent unit, <see langword="null"/> for a top-level organization.</param>
/// <param name="SortOrder">The display order among siblings.</param>
/// <param name="IsActive">Whether the unit is active; required, so a form without it deactivates nothing (review R4-A02).</param>
/// <param name="Edrpou">The code of an organization in the state register (ЄДРПОУ): left out, it stays as it is; blank, it is
/// removed.</param>
public sealed record UnitFormDto(
    string Code,
    string Name,
    string? ShortName,
    Guid TypeId,
    Guid? ParentId,
    int SortOrder,
    [Display(Name = "Статус")][Required] bool? IsActive,
    [Display(Name = "Код ЄДРПОУ")][MaxLength(32)] string? Edrpou = null);
