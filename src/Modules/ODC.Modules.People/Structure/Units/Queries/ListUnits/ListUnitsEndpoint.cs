using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnits;

/// <summary>
/// <c>GET /api/v1/organization-units/list</c>.
/// </summary>
internal sealed class ListUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapGet("list", HandleAsync).RequirePermission(Permissions.Structure.Manage);

    /// <summary>
    /// Lists the units for management: search, type and organization filters, sorting and paging.
    /// </summary>
    /// <param name="query">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<UnitListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListUnitsQuery query,
        IRequestHandler<ListUnitsQuery, Result<PagedResult<UnitListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
