using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Contracts.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;

/// <summary>
/// <c>GET /api/v1/contracts</c>.
/// </summary>
internal sealed class ListContractsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the contracts among the documents the current user sees.
    /// </summary>
    /// <param name="query">The paging, the sorting and the filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<ContractListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListContractsQuery query,
        IRequestHandler<ListContractsQuery, Result<PagedResult<ContractListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
