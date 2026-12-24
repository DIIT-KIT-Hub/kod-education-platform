using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.ApiKeys.Queries.ListAllApiKeys;

/// <summary>
/// <c>GET /api/v1/integrations/api-keys/all</c>.
/// </summary>
internal sealed class ListAllApiKeysEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("all", HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Lists the API keys of the people one administers in this organization, without their secrets.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys, those that work first.</returns>
    private static async Task<Ok<IReadOnlyList<ApiKeyDto>>> HandleAsync(IRequestHandler<ListAllApiKeysQuery, IReadOnlyList<ApiKeyDto>> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListAllApiKeysQuery(), cancellationToken));
}
