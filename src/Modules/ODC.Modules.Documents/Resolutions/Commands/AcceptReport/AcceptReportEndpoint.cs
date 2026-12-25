using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.AcceptReport;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/reports/{userId}/acceptance</c>.
/// </summary>
internal sealed class AcceptReportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/reports/{userId:guid}/acceptance", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Accepts a report.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="userId">Whose report.</param>
    /// <param name="body">The revision that was shown.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid userId,
        ResolutionRevisionDto body,
        IRequestHandler<AcceptReportCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AcceptReportCommand(id, userId, body.Revision!.Value), cancellationToken)).ToNoContent();
}
