using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Queries.ListDocumentComments;

/// <summary>
/// <c>GET /api/v1/documents/{id}/comments</c>.
/// </summary>
internal sealed class ListDocumentCommentsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/comments", HandleAsync);

    /// <summary>
    /// Lists the comments of a document, the newest first (20 a page). A person who sees the document only as its
    /// participant reads those written since they were put on the route.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="page">The page (from 1).</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<DocumentCommentsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDocumentCommentsQuery, Result<DocumentCommentsDto>> handler,
        CancellationToken cancellationToken,
        int page = 1)
        => (await handler.HandleAsync(new ListDocumentCommentsQuery(id, page), cancellationToken)).ToOk();
}
