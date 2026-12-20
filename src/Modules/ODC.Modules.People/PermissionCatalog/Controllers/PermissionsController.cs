using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.People.PermissionCatalog.Queries.ListPermissions;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.People.PermissionCatalog.Controllers;

/// <summary>
/// The catalog of permissions and the standard roles (static data: no request or handler needed).
/// </summary>
[Route("api/v1/permissions")]
internal sealed class PermissionsController : ApiControllerBase
{
    /// <summary>
    /// Lists every permission with its module and description.
    /// </summary>
    /// <returns>The permissions.</returns>
    [HttpGet]
    public Ok<List<PermissionDto>> ListPermissions() => TypedResults.Ok(Permissions.All.Select(PermissionDto.From).ToList());

    /// <summary>
    /// Lists the standard roles created at deployment with their default permissions (the manual's reference).
    /// </summary>
    /// <returns>The roles.</returns>
    [HttpGet("system-roles")]
    public Ok<List<SystemRoleDto>> ListSystemRoles() => TypedResults.Ok(SystemRoles.All.Select(SystemRoleDto.From).ToList());
}
