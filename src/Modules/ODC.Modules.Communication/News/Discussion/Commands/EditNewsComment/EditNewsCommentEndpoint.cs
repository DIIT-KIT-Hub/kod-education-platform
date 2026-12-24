using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;

/// <summary>
/// <c>PUT /api/v1/news/{articleId}/comments/{commentId}</c>.
/// </summary>
internal sealed class EditNewsCommentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("comments/{commentId:guid}", HandleAsync)
            .RequireRateLimiting(DiscussionRateLimitPolicies.NewsComments);

    /// <summary>
    /// Replaces the text of the current user's comment.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="comment">The new text.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid articleId,
        Guid commentId,
        CommentRequestDto comment,
        IRequestHandler<EditNewsCommentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EditNewsCommentCommand(articleId, commentId, comment.Body), cancellationToken)).ToNoContent();
}
