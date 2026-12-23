using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// <c>GET /api/v1/saved-routes</c>.
/// </summary>
internal sealed class ListSavedRoutesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the saved routes the user may use: the personal ones first, then the shared ones.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The routes.</returns>
    private static async Task<Ok<IReadOnlyList<SavedRouteDto>>> HandleAsync(
        IRequestHandler<ListSavedRoutesQuery, IReadOnlyList<SavedRouteDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListSavedRoutesQuery(), cancellationToken));
}
