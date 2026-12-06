using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Dtos;
using ODC.Modules.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Documents.Queries.GetDocument;

/// <summary>
/// <c>GET /api/v1/documents/{id}</c> and <c>GET /api/v1/documents/{id}/signatures</c>.
/// </summary>
internal sealed class GetDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var documents = DocumentService.MapDocuments(api);
        documents.MapGet("{id:guid}", HandleAsync);
        documents.MapGet("{id:guid}/signatures", ListSignaturesAsync);
    }

    /// <summary>
    /// Gets a document with its signing route and signatures.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document or the problem.</returns>
    private static async Task<Results<Ok<DocumentDetailsDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the signatures of a document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures.</returns>
    private static async Task<Results<Ok<IReadOnlyList<DocumentSignatureItemDto>>, ProblemHttpResult>> ListSignaturesAsync(
        Guid id,
        IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> handler,
        CancellationToken cancellationToken)
    {
        var document = await handler.HandleAsync(new GetDocumentQuery(id), cancellationToken);
        return document.IsSuccess ? TypedResults.Ok(document.Value.Signatures) : document.Error.ToProblem();
    }
}
