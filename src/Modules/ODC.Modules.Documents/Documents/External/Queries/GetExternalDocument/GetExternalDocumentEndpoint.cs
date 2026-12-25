using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;

/// <summary>
/// <c>GET /api/v1/external-signing/document</c>.
/// </summary>
internal sealed class GetExternalDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Shows the document's facts.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document.</returns>
    private static async Task<Results<Ok<ExternalDocumentDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetExternalDocumentQuery, Result<ExternalDocumentDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetExternalDocumentQuery(), cancellationToken)).ToOk();
}
