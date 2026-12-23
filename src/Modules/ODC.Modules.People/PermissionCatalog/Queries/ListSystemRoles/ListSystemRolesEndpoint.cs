using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.Modules.People.PermissionCatalog.Queries.ListSystemRoles;

/// <summary>
/// <c>GET /api/v1/permissions/system-roles</c>.
/// </summary>
internal sealed class ListSystemRolesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("system-roles", Handle);

    /// <summary>
    /// Lists the standard roles created at deployment with their default permissions (the manual's reference).
    /// </summary>
    /// <returns>The roles.</returns>
    private static Ok<List<SystemRoleDto>> Handle() => TypedResults.Ok(SystemRoles.All.Select(SystemRoleDto.From).ToList());
}
