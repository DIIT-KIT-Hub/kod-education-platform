using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;

/// <summary>
/// <c>POST /api/v1/documents/{id}/comments</c>.
/// </summary>
internal sealed class AddDocumentCommentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/comments", HandleAsync)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentComments);

    /// <summary>
    /// Adds a comment to a document that was sent and is not archived (else 409 <c>comments_closed</c>).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="comment">The comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the comment.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        DocumentCommentRequestDto comment,
        IRequestHandler<AddDocumentCommentCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddDocumentCommentCommand(id, comment.Body), cancellationToken)).ToCreated(_ => $"{ApiRoutes.Root}/documents/{id}/comments");
}
