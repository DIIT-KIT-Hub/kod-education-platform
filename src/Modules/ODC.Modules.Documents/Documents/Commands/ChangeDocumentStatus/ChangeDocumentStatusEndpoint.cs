using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/status</c>.
/// </summary>
internal sealed class ChangeDocumentStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => DocumentService.MapDocuments(api).MapPut("{id:guid}/status", HandleAsync)
        .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage);

    /// <summary>
    /// Changes the life-cycle state: submit for signing, withdraw to drafts or archive.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="status">The target state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DocumentStatusRequestDto status,
        IRequestHandler<ChangeDocumentStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeDocumentStatusCommand(id, status.Status!.Value), cancellationToken)).ToNoContent();
}
