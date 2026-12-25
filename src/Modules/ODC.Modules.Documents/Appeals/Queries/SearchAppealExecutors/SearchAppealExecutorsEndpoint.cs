using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.SearchAppealExecutors;

/// <summary>
/// <c>GET /api/v1/appeals/people</c>.
/// </summary>
internal sealed class SearchAppealExecutorsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("people", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds colleagues an appeal may be given to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name, two letters at least.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserLookupItemDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<SearchAppealExecutorsQuery, Result<IReadOnlyList<UserLookupItemDto>>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => (await handler.HandleAsync(new SearchAppealExecutorsQuery(term), cancellationToken)).ToOk();
}
