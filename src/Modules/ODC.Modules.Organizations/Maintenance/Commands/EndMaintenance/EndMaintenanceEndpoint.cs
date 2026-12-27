using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Maintenance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.EndMaintenance;

/// <summary>
/// <c>POST /api/v1/maintenance/windows/{id}/end</c>.
/// </summary>
internal sealed class EndMaintenanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("windows/{id:guid}/end", HandleAsync)
            .RequireRateLimiting(MaintenanceRateLimitPolicies.MaintenanceChanges);

    /// <summary>
    /// Ends a maintenance now, or calls off one that has not begun.
    /// </summary>
    /// <param name="id">The window.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<EndMaintenanceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndMaintenanceCommand(id), cancellationToken)).ToNoContent();
}
