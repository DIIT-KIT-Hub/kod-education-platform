using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ReturnReport;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/reports/{userId}/return</c>.
/// </summary>
internal sealed class ReturnReportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/reports/{userId:guid}/return", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Returns a report: its part waits for the person again.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="userId">Whose report.</param>
    /// <param name="body">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid userId,
        ReportReturnRequestDto body,
        IRequestHandler<ReturnReportCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReturnReportCommand(id, userId, body.Reason, body.Revision!.Value), cancellationToken)).ToNoContent();
}
