using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Queries.ListRoles;

/// <summary>
/// <c>GET /api/v1/roles</c>.
/// </summary>
internal sealed class ListRolesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists roles.
    /// </summary>
    /// <param name="query">The search, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<RoleListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListRolesQuery query,
        IRequestHandler<ListRolesQuery, Result<PagedResult<RoleListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
