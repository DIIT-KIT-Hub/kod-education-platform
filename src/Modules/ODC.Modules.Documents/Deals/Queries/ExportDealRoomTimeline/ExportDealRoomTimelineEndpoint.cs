using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;

/// <summary>
/// <c>POST /api/v1/deal-room-exports</c>.
/// </summary>
internal sealed class ExportDealRoomTimelineEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Writes the timeline of a deal room to a file. The background service makes the file; the person finds it among their
    /// jobs. A guest orders none.
    /// </summary>
    /// <param name="body">The room and the format.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        DealRoomExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportDealRoomTimelineQuery(body.RoomId!.Value, body.Format!.Value), context, cancellationToken);
}
