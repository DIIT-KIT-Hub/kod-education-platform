using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;

/// <summary>
/// <c>GET /api/v1/maintenance/windows</c>.
/// </summary>
internal sealed class ListMaintenanceWindowsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("windows", HandleAsync);

    /// <summary>
    /// Lists the maintenances of the cabinet: the open one first, then the newest, unless another order is asked for.
    /// </summary>
    /// <param name="query">The paging and the order.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<MaintenanceWindowDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListMaintenanceWindowsQuery query,
        IRequestHandler<ListMaintenanceWindowsQuery, Result<PagedResult<MaintenanceWindowDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
