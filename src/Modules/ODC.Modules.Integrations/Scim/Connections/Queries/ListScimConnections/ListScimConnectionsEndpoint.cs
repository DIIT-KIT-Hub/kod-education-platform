using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.Scim.Connections.Queries.ListScimConnections;

/// <summary>
/// <c>GET /api/v1/integrations/scim-connections</c>.
/// </summary>
internal sealed class ListScimConnectionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Lists the connections of the organization's identity system, those that work first; never a token.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connections.</returns>
    private static async Task<Ok<IReadOnlyList<ScimConnectionDto>>> HandleAsync(
        IRequestHandler<ListScimConnectionsQuery, IReadOnlyList<ScimConnectionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListScimConnectionsQuery(), cancellationToken));
}
