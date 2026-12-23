using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.RestoreDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/restore</c>.
/// </summary>
internal sealed class RestoreDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/restore", HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage);

    /// <summary>
    /// Takes a document back from the archive into the state it was archived in.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RestoreDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RestoreDocumentCommand(id), cancellationToken)).ToNoContent();
}
