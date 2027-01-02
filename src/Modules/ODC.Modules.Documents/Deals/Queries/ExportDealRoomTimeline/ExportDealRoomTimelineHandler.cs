using System.Globalization;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;

/// <summary>
/// Writes the lines into a file and audits it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="timeline">Reads the lines.</param>
/// <param name="exports">Makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportDealRoomTimelineHandler(OrganizationDbContext db, DealRoomDesk desk, DealRoomTimeline timeline, ReportExports exports, IAuditLogger audit)
    : IRequestHandler<ExportDealRoomTimelineQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportDealRoomTimelineQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var view = found.Value;
        return await exports.MakeAsync(
            db,
            request.Format,
            "deal-timeline",
            (rows, token) => ReadAsync(view, rows, token),
            count => audit.Add(
                AuditActions.DealRoomTimelineExported,
                nameof(DealRoom),
                view.Room.Id.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"«{view.Room.Name}»; подій: {count} ({request.Format})")),
            cancellationToken);
    }

    /// <summary>
    /// Reads the lines of the file, the earliest first.
    /// </summary>
    /// <param name="view">The room as the user sees it.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table.</returns>
    private async Task<Result<ReportTable>> ReadAsync(DealRoomView view, ReportRows rows, CancellationToken cancellationToken)
    {
        var (items, _) = await timeline.ReadAsync(view, null, cancellationToken);
        ReportColumn[] columns =
        [
            new(Texts.T("Час"), ReportColumnKind.Moment),
            new(Texts.T("Подія"), Weight: 1.5),
            new(Texts.T("Хто"), Weight: 1.2),
            new(Texts.T("Кого стосується"), Weight: 1.2),
            new(Texts.T("Номер документа"), ReportColumnKind.Code),
            new(Texts.T("Документ або файл"), Weight: 1.5),
        ];
        foreach (var item in items.Reverse())
        {
            rows.Add([item.Moment, DealRoomTimelineText.Of(item), item.Actor?.FullName, item.Person?.FullName ?? item.OnBehalfOf, item.RegistrationNumber, item.Title ?? item.FileName]);
        }

        var facts = new ReportFactList()
            .Add(Texts.T("Угода"), view.Room.Name)
            .Items;
        return new ReportTable(Texts.T("Хронологія угоди"), columns, rows, facts);
    }
}
