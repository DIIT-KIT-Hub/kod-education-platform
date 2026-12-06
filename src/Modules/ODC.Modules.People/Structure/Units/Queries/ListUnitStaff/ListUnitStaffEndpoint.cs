using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnitStaff;

/// <summary>
/// <c>GET /api/v1/organization-units/{id}/staff</c>.
/// </summary>
internal sealed class ListUnitStaffEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapGet("{id:guid}/staff", HandleAsync);

    /// <summary>
    /// Lists the staff of a unit.
    /// </summary>
    /// <param name="id">The unit.</param>
    /// <param name="paging">The search and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<UnitStaffItemDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [AsParameters] PageRequest paging,
        IRequestHandler<ListUnitStaffQuery, Result<PagedResult<UnitStaffItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUnitStaffQuery(id, paging), cancellationToken)).ToOk();
}
