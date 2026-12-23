using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.ListNewsCategories;

/// <summary>
/// <c>GET /api/v1/news-categories</c>.
/// </summary>
internal sealed class ListNewsCategoriesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the categories in their order.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The categories.</returns>
    private static async Task<Results<Ok<IReadOnlyList<NewsCategoryDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListNewsCategoriesQuery, Result<IReadOnlyList<NewsCategoryDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListNewsCategoriesQuery(), cancellationToken)).ToOk();
}
