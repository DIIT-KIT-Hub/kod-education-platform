using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetDocumentAcquaintance;

/// <summary>
/// <c>GET /api/v1/documents/{id}/acquaintance</c>.
/// </summary>
internal sealed class GetDocumentAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/acquaintance", HandleAsync);

    /// <summary>
    /// Tells what the person is asked to acknowledge in a document, and its rounds of acquaintance to whoever keeps them.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The acquaintance.</returns>
    private static async Task<Results<Ok<DocumentAcquaintanceDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentAcquaintanceQuery, Result<DocumentAcquaintanceDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentAcquaintanceQuery(id), cancellationToken)).ToOk();
}
