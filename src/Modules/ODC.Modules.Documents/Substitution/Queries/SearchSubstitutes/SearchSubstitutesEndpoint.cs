using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Queries.SearchSubstitutes;

/// <summary>
/// <c>GET /api/v1/members/{memberId}/absences/substitutes</c>.
/// </summary>
internal sealed class SearchSubstitutesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("substitutes", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds colleagues who may stand in for a person: those who may do on a route everything the person may.
    /// </summary>
    /// <param name="memberId">The person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name, two letters at least.</param>
    /// <returns>The colleagues.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserLookupItemDto>>, ProblemHttpResult>> HandleAsync(
        Guid memberId,
        IRequestHandler<SearchSubstitutesQuery, Result<IReadOnlyList<UserLookupItemDto>>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => (await handler.HandleAsync(new SearchSubstitutesQuery(memberId, term), cancellationToken)).ToOk();
}
