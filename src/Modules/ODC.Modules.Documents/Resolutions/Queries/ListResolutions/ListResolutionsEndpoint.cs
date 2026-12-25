using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ListResolutions;

/// <summary>
/// <c>GET /api/v1/resolutions</c>.
/// </summary>
internal sealed class ListResolutionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the resolutions assigned to the user, written by them, or under their control.
    /// </summary>
    /// <param name="query">The paging and the filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<ResolutionListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListResolutionsQuery query,
        IRequestHandler<ListResolutionsQuery, Result<PagedResult<ResolutionListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
