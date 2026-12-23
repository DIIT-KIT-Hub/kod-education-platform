using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// <c>GET /api/v1/news/{id}</c>.
/// </summary>
internal sealed class GetNewsArticleForEditEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.News.Manage);

    /// <summary>
    /// Gets an article for editing (drafts included) by its identifier.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The article or the problem.</returns>
    private static async Task<Results<Ok<NewsArticleDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetNewsArticleForEditQuery, Result<NewsArticleDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsArticleForEditQuery(id), cancellationToken)).ToOk();
}
