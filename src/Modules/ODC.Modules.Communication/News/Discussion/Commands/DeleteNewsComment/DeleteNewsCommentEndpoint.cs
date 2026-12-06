using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;

/// <summary>
/// <c>DELETE /api/v1/news/{articleId}/comments/{commentId}</c>.
/// </summary>
internal sealed class DeleteNewsCommentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => DiscussionAccess.MapDiscussion(api).MapDelete("comments/{commentId:guid}", HandleAsync);

    /// <summary>
    /// Deletes a comment (the author's own, or anyone's for a news manager of the article).
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid articleId, Guid commentId, IRequestHandler<DeleteNewsCommentCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteNewsCommentCommand(articleId, commentId), cancellationToken)).ToNoContent();
}
