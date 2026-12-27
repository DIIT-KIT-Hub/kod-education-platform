using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.EndMaintenanceBypass;

/// <summary>
/// <c>DELETE /api/v1/maintenance/bypass</c>.
/// </summary>
internal sealed class EndMaintenanceBypassEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("bypass", HandleAsync);

    /// <summary>
    /// Ends the bypass of this sign-in: the administrator sees the cabinet as everybody does.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="state">The maintenance as this process knows it.</param>
    /// <param name="bypass">Reads and removes the cookie.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, whether it was on or not.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        HttpContext context,
        MaintenanceState state,
        MaintenanceBypass bypass,
        IRequestHandler<EndMaintenanceBypassCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var snapshot = state.Snapshot;
        var ended = await handler.HandleAsync(new EndMaintenanceBypassCommand(bypass.IsOn(context, snapshot) ? snapshot.WindowId : null), cancellationToken);
        if (ended.IsSuccess)
        {
            MaintenanceBypass.End(context);
        }

        return ended.ToNoContent();
    }
}
