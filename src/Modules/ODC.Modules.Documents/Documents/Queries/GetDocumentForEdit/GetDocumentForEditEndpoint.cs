using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// <c>GET /api/v1/documents/{id}/edit</c>.
/// </summary>
internal sealed class GetDocumentForEditEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/edit", HandleAsync)
            .RequirePermission(Permissions.Documents.Create);

    /// <summary>
    /// Gets a document as the editor shows it: details, route and the signers whose signatures are on the current file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The editor's data.</returns>
    private static async Task<Results<Ok<DocumentEditModelDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentForEditQuery, Result<DocumentEditModelDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentForEditQuery(id), cancellationToken)).ToOk();
}
