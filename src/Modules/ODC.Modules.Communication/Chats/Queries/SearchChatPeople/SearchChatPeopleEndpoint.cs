using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.Chats.Queries.SearchChatPeople;

/// <summary>
/// <c>GET /api/v1/chats/people</c>.
/// </summary>
internal sealed class SearchChatPeopleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("people", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds people to write to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <returns>The people.</returns>
    private static async Task<Ok<IReadOnlyList<UserLookupItemDto>>> HandleAsync(
        IRequestHandler<SearchChatPeopleQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new SearchChatPeopleQuery(term), cancellationToken));
}
