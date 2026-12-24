using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Commands.DeleteDocumentComment;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}/comments/{commentId}</c>.
/// </summary>
internal sealed class DeleteDocumentCommentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/comments/{commentId:guid}", HandleAsync)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentComments);

    /// <summary>
    /// Deletes a comment: the current user's own, or anybody's when they manage the document. Its place in the list
    /// stays.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid commentId,
        IRequestHandler<DeleteDocumentCommentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteDocumentCommentCommand(id, commentId), cancellationToken)).ToNoContent();
}
