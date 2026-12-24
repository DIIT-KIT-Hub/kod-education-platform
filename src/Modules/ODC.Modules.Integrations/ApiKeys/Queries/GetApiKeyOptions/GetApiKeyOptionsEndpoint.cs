using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.ApiKeys.Queries.GetApiKeyOptions;

/// <summary>
/// <c>GET /api/v1/integrations/api-keys/options</c>.
/// </summary>
internal sealed class GetApiKeyOptionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("options", HandleAsync).RequirePermission(Permissions.Integrations.Use);

    /// <summary>
    /// Reads what the form of a new API key offers: the permissions the person holds here and the limits of a key.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The options.</returns>
    private static async Task<Ok<ApiKeyOptionsDto>> HandleAsync(IRequestHandler<GetApiKeyOptionsQuery, ApiKeyOptionsDto> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new GetApiKeyOptionsQuery(), cancellationToken));
}
