using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Maintenance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.BeginMaintenanceBypass;

/// <summary>
/// <c>PUT /api/v1/maintenance/bypass</c>.
/// </summary>
internal sealed class BeginMaintenanceBypassEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("bypass", HandleAsync)
            .RequireRateLimiting(MaintenanceRateLimitPolicies.MaintenanceChanges);

    /// <summary>
    /// Lets this sign-in of the administrator work in the cabinet until the maintenance under way ends.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="bypass">Writes the cookie.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 with the cookie.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        HttpContext context,
        MaintenanceBypass bypass,
        IRequestHandler<BeginMaintenanceBypassCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var begun = await handler.HandleAsync(new BeginMaintenanceBypassCommand(), cancellationToken);
        if (!begun.IsSuccess)
        {
            return begun.Error.ToProblem();
        }

        bypass.Begin(context, begun.Value);
        return TypedResults.NoContent();
    }
}
