using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// <c>GET /api/v1/news/{slug}</c>.
/// </summary>
internal sealed class GetNewsArticleBySlugEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{slug}", HandleAsync);

    /// <summary>
    /// Gets an article by its slug.
    /// </summary>
    /// <param name="slug">The address of the article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The article or the problem.</returns>
    private static async Task<Results<Ok<NewsArticleDto>, ProblemHttpResult>> HandleAsync(
        string slug,
        IRequestHandler<GetNewsArticleBySlugQuery, Result<NewsArticleDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsArticleBySlugQuery(slug), cancellationToken)).ToOk();
}
