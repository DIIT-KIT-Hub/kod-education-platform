using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDocumentCaseFile;

/// <summary>
/// <c>GET /api/v1/documents/{id}/case-file</c>.
/// </summary>
internal sealed class GetDocumentCaseFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/case-file", HandleAsync);

    /// <summary>
    /// Returns the case a document lies in; a guest is told of none.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The case and the user's actions.</returns>
    private static async Task<Results<Ok<DocumentCaseFileDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentCaseFileQuery, Result<DocumentCaseFileDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentCaseFileQuery(id), cancellationToken)).ToOk();
}
