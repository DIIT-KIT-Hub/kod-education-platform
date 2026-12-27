using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// <c>POST /api/v1/users/searches</c>.
/// </summary>
internal sealed class SearchUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("searches", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: a search whose taxpayer number travels in the body");

    /// <summary>
    /// Lists the accounts holding a taxpayer number (platform administrators only). The number comes in the body, never
    /// in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="search">The number with the filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<UserListItemDto>>, ProblemHttpResult>> HandleAsync(
        UserSearchRequestDto search,
        IRequestHandler<ListUsersQuery, Result<PagedResult<UserListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUsersQuery(search.ToFilter(), search.TaxNumber ?? string.Empty), cancellationToken)).ToOk();
}
