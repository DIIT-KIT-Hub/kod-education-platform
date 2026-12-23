using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// <c>GET /api/v1/documents/{id}</c>.
/// </summary>
internal sealed class GetDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a document with its signing route and signatures.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document or the problem.</returns>
    private static async Task<Results<Ok<DocumentDetailsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentQuery(id), cancellationToken)).ToOk();
}
