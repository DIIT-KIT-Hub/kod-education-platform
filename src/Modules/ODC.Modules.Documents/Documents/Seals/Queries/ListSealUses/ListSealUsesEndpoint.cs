using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Seals.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ListSealUses;

/// <summary>
/// <c>GET /api/v1/documents/seal-uses</c>.
/// </summary>
internal sealed class ListSealUsesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the uses of the organization's electronic seal, the newest first.
    /// </summary>
    /// <param name="query">The page, the days and the person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page of the journal.</returns>
    private static async Task<Ok<PagedResult<SealUseDto>>> HandleAsync(
        [AsParameters] ListSealUsesQuery query,
        IRequestHandler<ListSealUsesQuery, PagedResult<SealUseDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}
