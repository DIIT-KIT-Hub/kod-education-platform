using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Integrations.ApiKeys.Queries.ListApiKeys;

/// <summary>
/// <c>GET /api/v1/integrations/api-keys</c>.
/// </summary>
internal sealed class ListApiKeysEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists one's own API keys of every organization, without their secrets.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys, those that work first.</returns>
    private static async Task<Ok<IReadOnlyList<ApiKeyDto>>> HandleAsync(IRequestHandler<ListApiKeysQuery, IReadOnlyList<ApiKeyDto>> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListApiKeysQuery(), cancellationToken));
}
