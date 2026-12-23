using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// <c>GET /api/v1/users</c>.
/// </summary>
internal sealed class ListUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists user accounts.
    /// </summary>
    /// <param name="filter">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<UserListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] UserFilterDto filter,
        IRequestHandler<ListUsersQuery, Result<PagedResult<UserListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUsersQuery(filter), cancellationToken)).ToOk();
}
