using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;

/// <summary>
/// Writes the timeline of a deal room, as the user reads it, to a file.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="Format">The format.</param>
[NoPermission("the members of the room and whoever keeps the deals of its unit; the handler checks it")]
public sealed record ExportDealRoomTimelineQuery(Guid RoomId, ReportFormat Format) : IQuery<Result<DownloadableFile>>;
