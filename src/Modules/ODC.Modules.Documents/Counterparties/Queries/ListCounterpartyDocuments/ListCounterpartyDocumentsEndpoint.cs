using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyDocuments;

/// <summary>
/// <c>GET /api/v1/counterparties/{id}/documents</c>.
/// </summary>
internal sealed class ListCounterpartyDocumentsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/documents", HandleAsync);

    /// <summary>
    /// Lists the documents that name a counterparty: only those the current user sees in the register.
    /// </summary>
    /// <param name="id">The counterparty.</param>
    /// <param name="paging">The page, the search and the sorting, as of the register.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="archive">Whether to list the archived documents instead of the others.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<DocumentListItemDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [AsParameters] PageRequest paging,
        IRequestHandler<ListCounterpartyDocumentsQuery, Result<PagedResult<DocumentListItemDto>>> handler,
        CancellationToken cancellationToken,
        bool archive = false)
        => (await handler.HandleAsync(new ListCounterpartyDocumentsQuery(id, archive, paging), cancellationToken)).ToOk();
}
