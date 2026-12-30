using System.ComponentModel.DataAnnotations;
using ODC.Modules.People.Roles.Dtos;

namespace ODC.Modules.People.Roles.Commands.UpdateRole;

/// <summary>
/// Updates a role.
/// </summary>
/// <param name="Code">The code (ignored when updating).</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="Permissions">The granted permission codes.</param>
/// <param name="IsLeadership">Whether the role is a leadership position (its holders are listed first in a unit).</param>
/// <param name="Revision">The revision of the role the change was made from.</param>
public sealed record UpdateRoleRequestDto(
    string Code,
    string Name,
    string? Description,
    IReadOnlyList<string> Permissions,
    bool? IsLeadership,
    [Display(Name = "Версія запису")][Required] string? Revision) : RoleFormDto(Code, Name, Description, Permissions, IsLeadership);
