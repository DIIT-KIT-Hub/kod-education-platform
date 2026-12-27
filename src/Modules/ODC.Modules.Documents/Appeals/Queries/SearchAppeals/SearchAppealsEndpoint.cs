using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.SearchAppeals;

/// <summary>
/// <c>POST /api/v1/appeals/searches</c>.
/// </summary>
internal sealed class SearchAppealsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("searches", HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Searches)
            .WorksWhileReadOnly("a read: a search whose names travel in the body");

    /// <summary>
    /// Lists the appeals. The filters come in the body: a searched name never gets into an address.
    /// </summary>
    /// <param name="body">The filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<PagedResult<AppealListItemDto>>, ProblemHttpResult>> HandleAsync(
        AppealSearchRequestDto body,
        IRequestHandler<SearchAppealsQuery, Result<PagedResult<AppealListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SearchAppealsQuery(body), cancellationToken)).ToOk();
}
