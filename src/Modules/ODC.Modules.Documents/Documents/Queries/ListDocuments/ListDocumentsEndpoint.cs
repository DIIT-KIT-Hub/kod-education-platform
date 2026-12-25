using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.ListDocuments;

/// <summary>
/// <c>GET /api/v1/documents</c>.
/// </summary>
internal sealed class ListDocumentsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequireRateLimiting(SearchRateLimitPolicies.ContentSearch);

    /// <summary>
    /// Lists documents visible to the current user.
    /// </summary>
    /// <param name="query">The scope, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<DocumentListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListDocumentsQuery query,
        IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
