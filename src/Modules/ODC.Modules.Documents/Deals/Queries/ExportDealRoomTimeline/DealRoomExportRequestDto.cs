using System.ComponentModel.DataAnnotations;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;

/// <summary>
/// Body of <c>POST /api/v1/deal-room-exports</c>.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="Format">The format of the file.</param>
public sealed record DealRoomExportRequestDto(
    [Display(Name = "Угода")][Required] Guid? RoomId,
    [Display(Name = "Формат файлу")][Required] ReportFormat? Format);
