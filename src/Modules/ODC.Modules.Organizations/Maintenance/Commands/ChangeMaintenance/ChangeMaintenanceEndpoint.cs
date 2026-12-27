using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Maintenance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;

/// <summary>
/// <c>PUT /api/v1/maintenance/windows/{id}</c>.
/// </summary>
internal sealed class ChangeMaintenanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("windows/{id:guid}", HandleAsync)
            .RequireRateLimiting(MaintenanceRateLimitPolicies.MaintenanceChanges);

    /// <summary>
    /// Changes a planned or running maintenance. Once it has begun, its start and its announcement stand.
    /// </summary>
    /// <param name="id">The window.</param>
    /// <param name="maintenance">The window as it is to be, with the revision that was shown.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ChangeMaintenanceDto maintenance,
        IRequestHandler<ChangeMaintenanceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeMaintenanceCommand(id, maintenance.ToPlan(), maintenance.Revision!.Value), cancellationToken)).ToNoContent();
}
