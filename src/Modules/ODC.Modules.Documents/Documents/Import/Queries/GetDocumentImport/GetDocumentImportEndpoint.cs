using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.GetDocumentImport;

/// <summary>
/// <c>GET /api/v1/documents/{id}/import</c>.
/// </summary>
internal sealed class GetDocumentImportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/import", HandleAsync);

    /// <summary>
    /// Gets how a document signed elsewhere came into the cabinet and what the server found in its signatures.
    /// </summary>
    /// <param name="id">The document or its annex.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The import; 404 for a document made in the cabinet.</returns>
    private static async Task<Results<Ok<DocumentImportDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentImportQuery, Result<DocumentImportDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentImportQuery(id), cancellationToken)).ToOk();
}
