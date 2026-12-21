using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Queries.ListNewsCategories;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Controllers;

/// <summary>
/// The categories of the cabinet's news.
/// </summary>
[Route("api/v1/news-categories")]
[Tags("News")]
internal sealed class NewsCategoriesController : ApiControllerBase
{
    /// <summary>
    /// Lists the categories in their order.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The categories.</returns>
    [HttpGet]
    public async Task<Results<Ok<IReadOnlyList<NewsCategoryDto>>, ProblemHttpResult>> ListNewsCategoriesAsync(
        IRequestHandler<ListNewsCategoriesQuery, Result<IReadOnlyList<NewsCategoryDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListNewsCategoriesQuery(), cancellationToken)).ToOk();
}
