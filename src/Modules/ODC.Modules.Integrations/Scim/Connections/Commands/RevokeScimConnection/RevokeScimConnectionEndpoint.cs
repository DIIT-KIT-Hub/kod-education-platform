using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.RevokeScimConnection;

/// <summary>
/// <c>DELETE /api/v1/integrations/scim-connections/{id}</c>.
/// </summary>
internal sealed class RevokeScimConnectionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Revokes a connection: its token stops working at once, the accounts it created stay.
    /// </summary>
    /// <param name="id">The connection.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>No content.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<RevokeScimConnectionCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeScimConnectionCommand(id), cancellationToken)).ToNoContent();
}
