using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContractTotals;

/// <summary>
/// <c>GET /api/v1/contracts/totals</c>.
/// </summary>
internal sealed class GetContractTotalsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("totals", HandleAsync);

    /// <summary>
    /// Sums the contracts the filters of the register leave, by currency.
    /// </summary>
    /// <param name="query">The filters of the register.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sums.</returns>
    private static async Task<Results<Ok<IReadOnlyList<ContractTotalDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListContractsQuery query,
        IRequestHandler<GetContractTotalsQuery, Result<IReadOnlyList<ContractTotalDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetContractTotalsQuery(query), cancellationToken)).ToOk();
}
