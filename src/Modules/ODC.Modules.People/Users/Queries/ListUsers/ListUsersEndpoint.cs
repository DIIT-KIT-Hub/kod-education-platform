using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Contracts.Queries;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// <c>GET /api/v1/users</c>, <c>POST /api/v1/users/searches</c>, <c>GET /api/v1/users/units</c> and <c>GET /api/v1/users/roles</c>.
/// </summary>
internal sealed class ListUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var users = UserDirectory.MapUsers(api);
        users.MapGet(string.Empty, HandleAsync);
        users.MapPost("searches", SearchAsync);
        users.MapGet("units", ListUnitsAsync);
        users.MapGet("roles", ListRolesAsync);
    }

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

    /// <summary>
    /// Lists the accounts holding a taxpayer number (platform administrators only). The number comes in the body, never
    /// in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="search">The number with the filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<UserListItemDto>>, ProblemHttpResult>> SearchAsync(
        UserSearchRequestDto search,
        IRequestHandler<ListUsersQuery, Result<PagedResult<UserListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUsersQuery(search.ToFilter(), search.TaxNumber ?? string.Empty), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the units of the user filters (organizations the user sees) or of the position editor (organizations the
    /// user manages), in tree order.
    /// </summary>
    /// <param name="units">Lists the units of a permission scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="manage">Whether the units of the position editor are listed.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> ListUnitsAsync(
        IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> units,
        CancellationToken cancellationToken,
        bool manage = false)
        => TypedResults.Ok(await units.HandleAsync(new ListUnitOptionsQuery(manage ? Permissions.Users.Manage : Permissions.Users.View), cancellationToken));

    /// <summary>
    /// Lists the roles for the filters and the position editor.
    /// </summary>
    /// <param name="roles">Lists the roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    private static async Task<Ok<IReadOnlyList<RoleOptionDto>>> ListRolesAsync(IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>> roles, CancellationToken cancellationToken)
        => TypedResults.Ok(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));
}
