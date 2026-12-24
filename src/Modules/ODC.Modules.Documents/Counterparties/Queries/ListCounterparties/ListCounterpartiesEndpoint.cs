using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterparties;

/// <summary>
/// <c>GET /api/v1/counterparties</c>.
/// </summary>
internal sealed class ListCounterpartiesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the counterparties. A taxpayer number shows only its last digits to whoever does not keep the directory.
    /// </summary>
    /// <param name="query">The search, filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<CounterpartyListItemDto>>> HandleAsync(
        [AsParameters] ListCounterpartiesQuery query,
        IRequestHandler<ListCounterpartiesQuery, PagedResult<CounterpartyListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}
