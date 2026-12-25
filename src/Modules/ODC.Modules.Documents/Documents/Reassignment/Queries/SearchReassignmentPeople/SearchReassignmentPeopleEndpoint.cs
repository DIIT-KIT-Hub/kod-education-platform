using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.SearchReassignmentPeople;

/// <summary>
/// <c>GET /api/v1/document-reassignments/people</c>.
/// </summary>
internal sealed class SearchReassignmentPeopleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("people", HandleAsync)
            .RequirePermission(Permissions.Documents.Manage)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds whom documents wait for, or who works in the organization, by a part of the name.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name, two letters at least.</param>
    /// <param name="awaited">Whether to find the people the documents wait for.</param>
    /// <returns>The people.</returns>
    private static async Task<Ok<IReadOnlyList<UserLookupItemDto>>> HandleAsync(
        IRequestHandler<SearchReassignmentPeopleQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null,
        bool awaited = false)
        => TypedResults.Ok(await handler.HandleAsync(new SearchReassignmentPeopleQuery(term, awaited), cancellationToken));
}
