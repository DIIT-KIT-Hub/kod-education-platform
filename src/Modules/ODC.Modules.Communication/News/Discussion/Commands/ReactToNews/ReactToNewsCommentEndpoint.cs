using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;

/// <summary>
/// <c>POST /api/v1/news/{articleId}/comments/{commentId}/reactions/{kind}</c>.
/// </summary>
internal sealed class ReactToNewsCommentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("comments/{commentId:guid}/reactions/{kind}", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.NewsReactions);

    /// <summary>
    /// Sets the current user's reaction to a comment; the same reaction again removes it.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="kind">The reaction.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reactions to the comment.</returns>
    private static async Task<Results<Ok<ReactionSummaryDto>, ProblemHttpResult>> HandleAsync(
        Guid articleId,
        Guid commentId,
        ReactionKind kind,
        IRequestHandler<ReactToNewsCommand, Result<ReactionSummaryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReactToNewsCommand(articleId, commentId, kind), cancellationToken)).ToOk();
}
