using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;

/// <summary>
/// <c>GET /api/v1/documents/{id}/long-term-copies</c>.
/// </summary>
internal sealed class GetLongTermCopiesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/long-term-copies", HandleAsync);

    /// <summary>
    /// Returns the long-term copies of a document, or why there is none.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The copies.</returns>
    private static async Task<Results<Ok<DocumentLongTermCopiesDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetLongTermCopiesQuery, Result<DocumentLongTermCopiesDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetLongTermCopiesQuery(id), cancellationToken)).ToOk();
}
