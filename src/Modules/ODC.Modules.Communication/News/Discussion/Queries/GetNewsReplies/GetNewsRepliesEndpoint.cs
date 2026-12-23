using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsReplies;

/// <summary>
/// <c>GET /api/v1/news/{articleId}/comments/{commentId}/replies</c>.
/// </summary>
internal sealed class GetNewsRepliesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("comments/{commentId:guid}/replies", HandleAsync);

    /// <summary>
    /// Gets the next part of the replies of a long thread, in the order they were written.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The top-level comment of the thread.</param>
    /// <param name="after">Where the part begins (<c>moreAfter</c> of the thread or of the part before).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The replies.</returns>
    private static async Task<Results<Ok<NewsRepliesDto>, ProblemHttpResult>> HandleAsync(
        Guid articleId,
        Guid commentId,
        [FromQuery] string after,
        IRequestHandler<GetNewsRepliesQuery, Result<NewsRepliesDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsRepliesQuery(articleId, commentId, after), cancellationToken)).ToOk();
}
