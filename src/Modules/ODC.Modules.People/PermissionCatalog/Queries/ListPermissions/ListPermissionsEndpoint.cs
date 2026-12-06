using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.PermissionCatalog.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.PermissionCatalog.Queries.ListPermissions;

/// <summary>
/// <c>GET /api/v1/permissions</c> and <c>GET /api/v1/permissions/system-roles</c>: the catalog of permissions and the
/// standard roles (static data: no request or handler needed).
/// </summary>
internal sealed class ListPermissionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var permissions = api.MapGroup("permissions").WithTags("Permissions");
        permissions.MapGet(string.Empty, ListPermissions);
        permissions.MapGet("system-roles", ListSystemRoles);
    }

    /// <summary>
    /// Lists every permission with its module and description.
    /// </summary>
    /// <returns>The permissions.</returns>
    private static Ok<List<PermissionDto>> ListPermissions() => TypedResults.Ok(Permissions.All.Select(PermissionDto.From).ToList());

    /// <summary>
    /// Lists the standard roles created at deployment with their default permissions (the manual's reference).
    /// </summary>
    /// <returns>The roles.</returns>
    private static Ok<List<SystemRoleDto>> ListSystemRoles() => TypedResults.Ok(SystemRoles.All.Select(SystemRoleDto.From).ToList());
}
