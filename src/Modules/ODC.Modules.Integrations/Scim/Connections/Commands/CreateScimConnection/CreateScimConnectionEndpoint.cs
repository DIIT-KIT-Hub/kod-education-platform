using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.CreateScimConnection;

/// <summary>
/// <c>POST /api/v1/integrations/scim-connections</c>.
/// </summary>
internal sealed class CreateScimConnectionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Users.Manage)
            .RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Creates a connection of the organization's identity system (needs a fresh confirmation with the second factor); the answer
    /// alone holds its token.
    /// </summary>
    /// <param name="body">The connection.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The token.</returns>
    private static async Task<Results<Ok<ScimTokenDto>, ProblemHttpResult>> HandleAsync(
        ScimConnectionRequestDto body,
        IRequestHandler<CreateScimConnectionCommand, Result<ScimTokenDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateScimConnectionCommand(body.Name, body.UnitId!.Value, body.RoleId!.Value, body.LifetimeDays!.Value), cancellationToken)).ToOk();
}
