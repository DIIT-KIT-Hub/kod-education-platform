using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;

/// <summary>
/// <c>POST /api/v1/news/{articleId}/reactions/{kind}</c>.
/// </summary>
internal sealed class ReactToNewsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("reactions/{kind}", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.NewsReactions);

    /// <summary>
    /// Sets the current user's reaction to the article; the same reaction again removes it.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="kind">The reaction.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reactions to the article.</returns>
    private static async Task<Results<Ok<ReactionSummaryDto>, ProblemHttpResult>> HandleAsync(
        Guid articleId,
        ReactionKind kind,
        IRequestHandler<ReactToNewsCommand, Result<ReactionSummaryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReactToNewsCommand(articleId, null, kind), cancellationToken)).ToOk();
}
