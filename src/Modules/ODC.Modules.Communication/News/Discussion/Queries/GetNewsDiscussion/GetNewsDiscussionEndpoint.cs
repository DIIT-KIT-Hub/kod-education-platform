using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;

/// <summary>
/// <c>GET /api/v1/news/{articleId}/discussion</c>.
/// </summary>
internal sealed class GetNewsDiscussionEndpoint : IEndpoint
{
    /// <summary>
    /// The threads of a page unless the client asks for another number.
    /// </summary>
    private const int DefaultPageSize = 10;

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("discussion", HandleAsync);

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
    private static async Task<Results<Ok<NewsDiscussionDto>, ProblemHttpResult>> HandleAsync(
        Guid articleId,
        IRequestHandler<GetNewsDiscussionQuery, Result<NewsDiscussionDto>> handler,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = DefaultPageSize,
        CommentSort sort = CommentSort.Oldest)
        => (await handler.HandleAsync(new GetNewsDiscussionQuery(articleId, page, pageSize, sort), cancellationToken)).ToOk();
}
