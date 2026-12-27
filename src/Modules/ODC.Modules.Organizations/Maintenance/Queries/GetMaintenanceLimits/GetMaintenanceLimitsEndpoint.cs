using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceLimits;

/// <summary>
/// <c>GET /api/v1/maintenance/limits</c>.
/// </summary>
internal sealed class GetMaintenanceLimitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("limits", HandleAsync);

    /// <summary>
    /// Tells how long a maintenance may be and how far ahead it may be planned.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The limits.</returns>
    private static async Task<Results<Ok<MaintenanceLimitsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetMaintenanceLimitsQuery, Result<MaintenanceLimitsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetMaintenanceLimitsQuery(), cancellationToken)).ToOk();
}
