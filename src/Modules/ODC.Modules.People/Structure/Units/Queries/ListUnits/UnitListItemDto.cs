using ODC.SharedKernel.Models;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnits;

/// <summary>
/// A row of the unit management grid.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="ParentName">The parent unit name.</param>
/// <param name="IsActive">Whether the unit is active.</param>
/// <param name="StaffCount">The number of positions.</param>
public sealed record UnitListItemDto(Guid Id, string Code, string Name, UnitTypeRefDto Type, string? ParentName, bool IsActive, int StaffCount);
