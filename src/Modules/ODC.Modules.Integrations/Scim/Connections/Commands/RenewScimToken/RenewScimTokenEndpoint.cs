using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.RenewScimToken;

/// <summary>
/// <c>POST /api/v1/integrations/scim-connections/{id}/token</c>.
/// </summary>
internal sealed class RenewScimTokenEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/token", HandleAsync)
            .RequirePermission(Permissions.Users.Manage)
            .RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Gives a connection a new token (needs a fresh confirmation with the second factor); the former one stops working at once.
    /// </summary>
    /// <param name="id">The connection.</param>
    /// <param name="body">The life of the token.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The token.</returns>
    private static async Task<Results<Ok<ScimTokenDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ScimTokenRequestDto body,
        IRequestHandler<RenewScimTokenCommand, Result<ScimTokenDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RenewScimTokenCommand(id, body.LifetimeDays!.Value), cancellationToken)).ToOk();
}
