using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.People.Users.Queries.ListUserRoles;

/// <summary>
/// <c>GET /api/v1/users/roles</c>.
/// </summary>
internal sealed class ListUserRolesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("roles", HandleAsync);

    /// <summary>
    /// Lists the roles for the filters and the position editor.
    /// </summary>
    /// <param name="roles">Lists the roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    private static async Task<Ok<IReadOnlyList<RoleOptionDto>>> HandleAsync(
        IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>> roles,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));
}
