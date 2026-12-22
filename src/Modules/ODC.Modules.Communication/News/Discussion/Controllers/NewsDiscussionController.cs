using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;
using ODC.Modules.Communication.News.Discussion.Queries.GetNewsReplies;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Controllers;

/// <summary>
/// The discussion under an article: comments and reactions, open to every signed-in person.
/// </summary>
[Route("api/v1/news/{articleId:guid}")]
internal sealed class NewsDiscussionController : ApiControllerBase
{
    /// <summary>
    /// Gets the reactions to an article and one page of its comment threads, each with its branch of replies (the first ones of a long branch).
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="page">The 1-based page of threads.</param>
    /// <param name="pageSize">The threads per page.</param>
    /// <param name="sort">The order of the threads (as they were written unless the reader chose another).</param>
    /// <returns>The discussion.</returns>
    [HttpGet("discussion")]
    public async Task<Results<Ok<NewsDiscussionDto>, ProblemHttpResult>> GetNewsDiscussionAsync(
        Guid articleId,
        IRequestHandler<GetNewsDiscussionQuery, Result<NewsDiscussionDto>> handler,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = DiscussionAccess.PageSize,
        CommentSort sort = CommentSort.Oldest)
        => (await handler.HandleAsync(new GetNewsDiscussionQuery(articleId, page, pageSize, sort), cancellationToken)).ToOk();

    /// <summary>
    /// Gets the next part of the replies of a long thread, in the order they were written.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The top-level comment of the thread.</param>
    /// <param name="after">Where the part begins (<c>moreAfter</c> of the thread or of the part before).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The replies.</returns>
    [HttpGet("comments/{commentId:guid}/replies")]
    public async Task<Results<Ok<NewsRepliesDto>, ProblemHttpResult>> GetNewsRepliesAsync(
        Guid articleId,
        Guid commentId,
        [FromQuery] string after,
        IRequestHandler<GetNewsRepliesQuery, Result<NewsRepliesDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsRepliesQuery(articleId, commentId, after), cancellationToken)).ToOk();

    /// <summary>
    /// Adds a comment or a reply.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="comment">The comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost("comments")]
    [EnableRateLimiting(RateLimitPolicies.NewsComments)]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> CommentOnNewsAsync(
        Guid articleId,
        CommentRequestDto comment,
        IRequestHandler<CommentOnNewsCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CommentOnNewsCommand(articleId, comment.ParentId, comment.Body), cancellationToken))
            .ToCreated(_ => $"{ApiRoutes.Root}/news/{articleId}/discussion");

    /// <summary>
    /// Replaces the text of the current user's comment.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="comment">The new text.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("comments/{commentId:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> EditNewsCommentAsync(
        Guid articleId,
        Guid commentId,
        CommentRequestDto comment,
        IRequestHandler<EditNewsCommentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EditNewsCommentCommand(articleId, commentId, comment.Body), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a comment (the author's own, or anyone's for whoever manages the news).
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("comments/{commentId:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteNewsCommentAsync(
        Guid articleId,
        Guid commentId,
        IRequestHandler<DeleteNewsCommentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteNewsCommentCommand(articleId, commentId), cancellationToken)).ToNoContent();

    /// <summary>
    /// Sets the current user's reaction to the article; the same reaction again removes it.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="kind">The reaction.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reactions to the article.</returns>
    [HttpPost("reactions/{kind}")]
    [EnableRateLimiting(RateLimitPolicies.NewsReactions)]
    public async Task<Results<Ok<ReactionSummaryDto>, ProblemHttpResult>> ReactToNewsAsync(
        Guid articleId,
        ReactionKind kind,
        IRequestHandler<ReactToNewsCommand, Result<ReactionSummaryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReactToNewsCommand(articleId, null, kind), cancellationToken)).ToOk();

    /// <summary>
    /// Sets the current user's reaction to a comment; the same reaction again removes it.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="kind">The reaction.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reactions to the comment.</returns>
    [HttpPost("comments/{commentId:guid}/reactions/{kind}")]
    [EnableRateLimiting(RateLimitPolicies.NewsReactions)]
    public async Task<Results<Ok<ReactionSummaryDto>, ProblemHttpResult>> ReactToNewsCommentAsync(
        Guid articleId,
        Guid commentId,
        ReactionKind kind,
        IRequestHandler<ReactToNewsCommand, Result<ReactionSummaryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReactToNewsCommand(articleId, commentId, kind), cancellationToken)).ToOk();
}
