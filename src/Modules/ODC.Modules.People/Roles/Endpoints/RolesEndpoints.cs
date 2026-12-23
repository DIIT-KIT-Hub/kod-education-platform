using ODC.Modules.People.Roles.Commands.CreateRole;
using ODC.Modules.People.Roles.Commands.DeleteRole;
using ODC.Modules.People.Roles.Commands.UpdateRole;
using ODC.Modules.People.Roles.Queries.GetRole;
using ODC.Modules.People.Roles.Queries.ListRoles;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Roles.Endpoints;

/// <summary>
/// The roles every organization shares, with their permissions.
/// </summary>
internal static class RolesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/roles</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapRoles(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/roles")
            .WithTags("Roles")
            .RequirePermission(Permissions.Roles.Manage)
            .MapEndpoint<ListRolesEndpoint>()
            .MapEndpoint<GetRoleEndpoint>()
            .MapEndpoint<CreateRoleEndpoint>()
            .MapEndpoint<UpdateRoleEndpoint>()
            .MapEndpoint<DeleteRoleEndpoint>();
}
