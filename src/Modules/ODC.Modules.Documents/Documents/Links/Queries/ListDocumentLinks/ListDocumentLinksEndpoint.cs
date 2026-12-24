using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;

/// <summary>
/// <c>GET /api/v1/documents/{id}/links</c>.
/// </summary>
internal sealed class ListDocumentLinksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/links", HandleAsync);

    /// <summary>
    /// Lists the links of a document, in both directions, to the documents the current user sees.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The links.</returns>
    private static async Task<Results<Ok<DocumentLinksDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDocumentLinksQuery, Result<DocumentLinksDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListDocumentLinksQuery(id), cancellationToken)).ToOk();
}
