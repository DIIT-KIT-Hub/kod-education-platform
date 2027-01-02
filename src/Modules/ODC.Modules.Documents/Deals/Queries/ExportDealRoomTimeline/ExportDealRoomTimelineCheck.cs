using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;

/// <summary>
/// A room the user is not in is not found before anything is ordered.
/// </summary>
/// <param name="desk">The shared rules of the rooms.</param>
internal sealed class ExportDealRoomTimelineCheck(DealRoomDesk desk) : IReportOrderCheck<ExportDealRoomTimelineQuery>
{
    /// <inheritdoc />
    public async Task<Error?> CheckAsync(ExportDealRoomTimelineQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var found = await desk.FindAsync(query.RoomId, cancellationToken);
        return found.IsSuccess ? null : found.Error;
    }
}
