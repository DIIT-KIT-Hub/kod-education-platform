using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;

/// <summary>
/// <c>GET /api/v1/resolutions/control</c>.
/// </summary>
internal sealed class GetControlBoardEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("control", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.Control, Permissions.Documents.Manage);

    /// <summary>
    /// Sums up the resolutions under control in the units the user watches.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="days">The period of the executed ones: 30 (the default), 90 or 365 days.</param>
    /// <returns>The figures.</returns>
    private static async Task<Results<Ok<ControlBoardDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetControlBoardQuery, Result<ControlBoardDto>> handler,
        CancellationToken cancellationToken,
        int days = GetControlBoardHandler.DefaultDays)
        => (await handler.HandleAsync(new GetControlBoardQuery(days), cancellationToken)).ToOk();
}
