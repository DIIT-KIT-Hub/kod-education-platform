using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.ApiKeys.Commands.RevokeApiKey;

/// <summary>
/// <c>DELETE /api/v1/integrations/api-keys/{id}</c>.
/// </summary>
internal sealed class RevokeApiKeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Revokes one's own API key: it stops working at once.
    /// </summary>
    /// <param name="id">The key.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404 for a key that is not one's own.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<RevokeApiKeyCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeApiKeyCommand(id), cancellationToken)).ToNoContent();
}
