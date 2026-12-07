using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.DeleteDocument;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}</c>.
/// </summary>
internal sealed class DeleteDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => DocumentService.MapDocuments(api).MapDelete("{id:guid}", HandleAsync)
        .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage);

    /// <summary>
    /// Deletes a document without signatures.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DeleteDocumentCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteDocumentCommand(id), cancellationToken)).ToNoContent();
}
