using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Views.Commands.RecordDocumentView;

/// <summary>
/// <c>POST /api/v1/documents/{id}/views</c>.
/// </summary>
internal sealed class RecordDocumentViewEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/views", HandleAsync)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentViews)
            .WorksWhileReadOnly("a mark of what the person has read");

    /// <summary>
    /// Records that the current user opened the card of a document (the author's own views are not counted).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RecordDocumentViewCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RecordDocumentViewCommand(id), cancellationToken)).ToNoContent();
}
