using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.Scim.Connections.Queries.GetScimOptions;

/// <summary>
/// <c>GET /api/v1/integrations/scim-connections/options</c>.
/// </summary>
internal sealed class GetScimOptionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("options", HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Reads what the form of a new connection offers: the units, the roles a connection may give, the limits and the base
    /// address of SCIM.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The options.</returns>
    private static async Task<Ok<ScimOptionsDto>> HandleAsync(IRequestHandler<GetScimOptionsQuery, ScimOptionsDto> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new GetScimOptionsQuery(), cancellationToken));
}
