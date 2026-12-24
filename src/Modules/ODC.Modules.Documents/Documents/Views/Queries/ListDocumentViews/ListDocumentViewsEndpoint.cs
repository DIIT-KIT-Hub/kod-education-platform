using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;

/// <summary>
/// <c>GET /api/v1/documents/{id}/views</c>.
/// </summary>
internal sealed class ListDocumentViewsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/views", HandleAsync);

    /// <summary>
    /// Lists who opened a document and who of its route has not yet (the author and the managers of the document only;
    /// 403 for anyone else who sees it).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private static async Task<Results<Ok<DocumentViewsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDocumentViewsQuery, Result<DocumentViewsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListDocumentViewsQuery(id), cancellationToken)).ToOk();
}
