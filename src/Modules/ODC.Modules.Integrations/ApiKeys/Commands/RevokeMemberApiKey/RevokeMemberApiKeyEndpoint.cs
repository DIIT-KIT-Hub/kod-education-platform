using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.ApiKeys.Commands.RevokeMemberApiKey;

/// <summary>
/// <c>DELETE /api/v1/integrations/api-keys/all/{id}</c>.
/// </summary>
internal sealed class RevokeMemberApiKeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("all/{id:guid}", HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Revokes the API key of a person one administers in this organization.
    /// </summary>
    /// <param name="id">The key.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404 for a key one does not administer.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<RevokeMemberApiKeyCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeMemberApiKeyCommand(id), cancellationToken)).ToNoContent();
}
