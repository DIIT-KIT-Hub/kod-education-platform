using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListDestructionActs;

/// <summary>
/// <c>GET /api/v1/destruction-acts</c>.
/// </summary>
internal sealed class ListDestructionActsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the acts whose every case the user keeps or decides on.
    /// </summary>
    /// <param name="query">The filter and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<DestructionActListItemDto>>> HandleAsync(
        [AsParameters] ListDestructionActsQuery query,
        IRequestHandler<ListDestructionActsQuery, PagedResult<DestructionActListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}
