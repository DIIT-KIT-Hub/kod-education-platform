using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.People.Users.Queries.ListImportRoles;

/// <summary>
/// <c>GET /api/v1/user-imports/roles</c>.
/// </summary>
internal sealed class ListImportRolesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("roles", HandleAsync);

    /// <summary>
    /// Lists the role codes the import file may use.
    /// </summary>
    /// <param name="roles">Lists the roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    private static async Task<Ok<IReadOnlyList<RoleOptionDto>>> HandleAsync(
        IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>> roles,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));
}
