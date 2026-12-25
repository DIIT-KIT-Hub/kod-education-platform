using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// <c>GET /api/v1/documents/{id}/contract</c>.
/// </summary>
internal sealed class GetContractEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/contract", HandleAsync);

    /// <summary>
    /// Gets the terms of a contract with their changes and the documents that belong to it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The card; 404 for a document that is no contract.</returns>
    private static async Task<Results<Ok<ContractDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetContractQuery, Result<ContractDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetContractQuery(id), cancellationToken)).ToOk();
}
