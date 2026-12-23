using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;

/// <summary>
/// <c>POST /api/v1/news/{articleId}/comments</c>.
/// </summary>
internal sealed class CommentOnNewsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("comments", HandleAsync)
            .RequireRateLimiting(DiscussionRateLimitPolicies.NewsComments);

    /// <summary>
    /// Adds a comment or a reply.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="comment">The comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid articleId,
        CommentRequestDto comment,
        IRequestHandler<CommentOnNewsCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CommentOnNewsCommand(articleId, comment.ParentId, comment.Body), cancellationToken))
            .ToCreated(_ => $"{ApiRoutes.Root}/news/{articleId}/discussion");
}
