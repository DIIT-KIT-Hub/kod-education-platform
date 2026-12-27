using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;

/// <summary>
/// <c>GET /api/v1/maintenance</c>.
/// </summary>
internal sealed class GetMaintenanceStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .AllowAnonymous();

    /// <summary>
    /// Tells anybody whether a maintenance of the cabinet is announced or under way, and a signed-in person whether they
    /// manage it and work during it.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="state">The maintenance as this process knows it.</param>
    /// <param name="bypass">The bypass of an administrator's sign-in.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    private static async Task<Results<Ok<MaintenanceStatusDto>, ProblemHttpResult>> HandleAsync(
        HttpContext context,
        MaintenanceState state,
        MaintenanceBypass bypass,
        IRequestHandler<GetMaintenanceStatusQuery, Result<MaintenanceStatusDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetMaintenanceStatusQuery(bypass.IsOn(context, state.Snapshot)), cancellationToken)).ToOk();
}
