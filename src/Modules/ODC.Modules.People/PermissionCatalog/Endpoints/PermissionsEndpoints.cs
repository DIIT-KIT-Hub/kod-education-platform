using ODC.Modules.People.PermissionCatalog.Queries.ListPermissions;
using ODC.Modules.People.PermissionCatalog.Queries.ListSystemRoles;
using ODC.Platform.Endpoints;

namespace ODC.Modules.People.PermissionCatalog.Endpoints;

/// <summary>
/// The catalog of permissions and the standard roles (static data: no request or handler needed).
/// </summary>
internal static class PermissionsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/permissions</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapPermissions(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/permissions")
            .WithTags("Permissions")
            .MapEndpoint<ListPermissionsEndpoint>()
            .MapEndpoint<ListSystemRolesEndpoint>();
}
