using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ReportResolution;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/reports</c>.
/// </summary>
internal sealed class ReportResolutionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/reports", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Reports about a part of a resolution, again too after a report was returned.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">The report.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionReportRequestDto body,
        IRequestHandler<ReportResolutionCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReportResolutionCommand(id, body.UserId!.Value, body.Text, body.DocumentIds ?? [], body.Revision!.Value), cancellationToken)).ToNoContent();
}
