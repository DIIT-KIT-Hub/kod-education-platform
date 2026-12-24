using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Commands.EditDocumentComment;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/comments/{commentId}</c>.
/// </summary>
internal sealed class EditDocumentCommentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/comments/{commentId:guid}", HandleAsync)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentComments);

    /// <summary>
    /// Changes the current user's own comment (it counts toward the limit like a new one).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="comment">The new text.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid commentId,
        DocumentCommentRequestDto comment,
        IRequestHandler<EditDocumentCommentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EditDocumentCommentCommand(id, commentId, comment.Body), cancellationToken)).ToNoContent();
}
