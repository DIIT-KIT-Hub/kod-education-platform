using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.SearchContractPeople;

/// <summary>
/// <c>GET /api/v1/contracts/people</c>.
/// </summary>
internal sealed class SearchContractPeopleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("people", HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds people of the organization who may be responsible for a contract.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name, two letters at least.</param>
    /// <returns>The people.</returns>
    private static async Task<Ok<IReadOnlyList<UserLookupItemDto>>> HandleAsync(
        IRequestHandler<SearchContractPeopleQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new SearchContractPeopleQuery(term), cancellationToken));
}
