using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.SearchAssignees;

/// <summary>
/// <c>GET /api/v1/resolutions/people</c>.
/// </summary>
internal sealed class SearchAssigneesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("people", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds colleagues a resolution may be given to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name, two letters at least.</param>
    /// <returns>The colleagues.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserLookupItemDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<SearchAssigneesQuery, Result<IReadOnlyList<UserLookupItemDto>>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => (await handler.HandleAsync(new SearchAssigneesQuery(term), cancellationToken)).ToOk();
}
