using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// <c>GET /api/v1/news/{slug}</c> and <c>GET /api/v1/news/{id}</c>.
/// </summary>
internal sealed class GetNewsArticleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var news = NewsService.MapNews(api);
        news.MapGet("{slug}", GetBySlugAsync);
        news.MapGet("{id:guid}", GetForEditAsync).RequirePermission(Permissions.News.Manage);
    }

    /// <summary>
    /// Gets an article by its slug.
    /// </summary>
    /// <param name="slug">The address of the article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The article or the problem.</returns>
    private static async Task<Results<Ok<NewsArticleDto>, ProblemHttpResult>> GetBySlugAsync(string slug, IRequestHandler<GetNewsArticleBySlugQuery, Result<NewsArticleDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsArticleBySlugQuery(slug), cancellationToken)).ToOk();

    /// <summary>
    /// Gets an article for editing (drafts included) by its identifier.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The article or the problem.</returns>
    private static async Task<Results<Ok<NewsArticleDto>, ProblemHttpResult>> GetForEditAsync(Guid id, IRequestHandler<GetNewsArticleForEditQuery, Result<NewsArticleDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsArticleForEditQuery(id), cancellationToken)).ToOk();
}
