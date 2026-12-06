using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.ListNews;

/// <summary>
/// <c>GET /api/v1/news</c>.
/// </summary>
internal sealed class ListNewsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => NewsService.MapNews(api).MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists published news (managers may include drafts).
    /// </summary>
    /// <param name="query">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<NewsListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListNewsQuery query,
        IRequestHandler<ListNewsQuery, Result<PagedResult<NewsListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
