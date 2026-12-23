using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// <c>GET /api/v1/documents/{id}/signatures</c>.
/// </summary>
internal sealed class ListDocumentSignaturesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/signatures", HandleAsync);

    /// <summary>
    /// Lists the signatures of a document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures.</returns>
    private static async Task<Results<Ok<IReadOnlyList<DocumentSignatureItemDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> handler,
        CancellationToken cancellationToken)
    {
        var document = await handler.HandleAsync(new GetDocumentQuery(id), cancellationToken);
        return document.IsSuccess ? TypedResults.Ok(document.Value.Signatures) : document.Error.ToProblem();
    }
}
