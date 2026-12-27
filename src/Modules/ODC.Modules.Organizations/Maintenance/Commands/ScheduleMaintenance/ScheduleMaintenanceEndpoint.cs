using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Maintenance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.ScheduleMaintenance;

/// <summary>
/// <c>POST /api/v1/maintenance/windows</c>.
/// </summary>
internal sealed class ScheduleMaintenanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("windows", HandleAsync)
            .RequireRateLimiting(MaintenanceRateLimitPolicies.MaintenanceChanges);

    /// <summary>
    /// Plans a maintenance of the cabinet, or begins one now. Only one is open at a time.
    /// </summary>
    /// <param name="maintenance">What it closes and when.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        MaintenanceRequestDto maintenance,
        IRequestHandler<ScheduleMaintenanceCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ScheduleMaintenanceCommand(maintenance.ToPlan()), cancellationToken))
            .ToCreated(static _ => $"{ApiRoutes.Root}/maintenance/windows");
}
