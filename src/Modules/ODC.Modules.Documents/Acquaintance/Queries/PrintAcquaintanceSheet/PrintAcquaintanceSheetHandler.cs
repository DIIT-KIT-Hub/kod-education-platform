using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;
using ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;
using ODC.Modules.Documents.Documents.PrintedForms.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;

/// <summary>
/// Reads the head of the round as its page does — who keeps a round is decided there — with everybody the filters leave, and
/// lays them out.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="sheets">Reads the head of the sheet.</param>
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the PDF.</param>
internal sealed class PrintAcquaintanceSheetHandler(
    OrganizationDbContext db,
    IRequestHandler<GetAcquaintanceSheetQuery, Result<AcquaintanceSheetDto>> sheets,
    ReportLimits limits,
    IReportWriter writer) : IRequestHandler<PrintAcquaintanceSheetQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// What stands in a cell without a value.
    /// </summary>
    private const string None = "—";

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(PrintAcquaintanceSheetQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything is read first, at one moment; the file is written after the reads ended.
        var read = await ModelRules.InSnapshotAsync(db, token => ReadAsync(request, token), cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var (sheet, rows) = read.Value;
        return await writer.WriteAsync(Compose(sheet, request, rows), PrintedBlocks.FileName("acquaintance", sheet.RegistrationNumber), cancellationToken);
    }

    /// <summary>
    /// Lays the sheet out.
    /// </summary>
    /// <param name="sheet">The head.</param>
    /// <param name="request">The filters.</param>
    /// <param name="rows">The people.</param>
    /// <returns>The sheet.</returns>
    private static ReportPaper Compose(AcquaintanceSheetDto sheet, PrintAcquaintanceSheetQuery request, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        var round = sheet.Round;
        var facts = new ReportFactList()
            .Add(Texts.T("Реєстраційний номер"), sheet.RegistrationNumber)
            .Add(Texts.T("Документ завершено"), sheet.CompletedAt is { } completed ? ReportValues.Moment(completed) : null)
            .Add("SHA-256", sheet.FileSha256)
            .Add(Texts.T("Кого ознайомлюють"), string.Join("; ", sheet.Sources))
            .Add(Texts.T("Хто розпочав"), round.StartedBy.FullName)
            .Add(Texts.T("Початок ознайомлення"), ReportValues.Moment(round.StartedAt))
            .Add(Texts.T("Ознайомитися до"), round.DueAt is { } due ? ReportValues.Day(due) : null)
            .Add(Texts.T("Примітка"), round.Note)
            .Add(Texts.T("Ознайомлення закрито"), round.ClosedAt is { } closed ? ReportValues.Moment(closed) : null)
            .Add(Texts.T("Підсумок"), Texts.T("Ознайомилися {0} з {1}", round.Acknowledged.ToString("N0", CultureInfo.CurrentCulture), round.Recipients.ToString("N0", CultureInfo.CurrentCulture)))
            .Items;
        List<ReportBlock> blocks =
        [
            new ReportText(Texts.T("Ознайомлення працівників з електронним документом"), IsMuted: true),
            new ReportFacts(facts),
            new ReportHeading(Texts.T("Працівники")),
        ];

        var filters = new[] { request.UnitId is { } unit ? sheet.Units.FirstOrDefault(u => u.Id == unit)?.Name : null, NameOf(request.State) };
        if (filters.Where(static f => !string.IsNullOrEmpty(f)).ToList() is { Count: > 0 } chosen)
        {
            blocks.Add(new ReportText(string.Join(" · ", chosen)));
        }

        blocks.Add(rows.Count == 0 ? new ReportText(Texts.T("Працівників не знайдено")) : new ReportGrid(Columns(round.RequiresSignature), rows));
        if (round.RequiresSignature)
        {
            blocks.Add(new ReportText(Texts.T("Підпис засвідчує заяву працівника про ознайомлення. Він не є підписом самого документа."), IsMuted: true));
        }

        return new ReportPaper(Texts.T("Лист ознайомлення"), sheet.Title, blocks);
    }

    /// <summary>
    /// The name of a filter by the state.
    /// </summary>
    /// <param name="state">The filter.</param>
    /// <returns>The name, or <see langword="null"/> when everybody is taken.</returns>
    private static string? NameOf(AcquaintanceEntryState? state) => state switch
    {
        null => null,
        AcquaintanceEntryState.Acknowledged => Texts.T("Ознайомилися"),
        _ => Texts.T("Ще не ознайомилися"),
    };

    /// <summary>
    /// The columns of the people.
    /// </summary>
    /// <param name="isSigned">Whether the acknowledgements are signed.</param>
    /// <returns>The columns.</returns>
    private static List<ReportColumn> Columns(bool isSigned)
    {
        List<ReportColumn> columns =
        [
            new(Texts.T("Працівник"), Weight: 1.5),
            new(Texts.T("Посада"), Weight: 1.5),
            new(Texts.T("Підрозділ"), Weight: 1.5),
            new(Texts.T("Ознайомлення")),
        ];
        if (isSigned)
        {
            columns.Add(new ReportColumn(Texts.T("Сертифікат підпису"), Weight: 1.5));
        }

        return columns;
    }

    /// <summary>
    /// Reads the head and the people.
    /// </summary>
    /// <param name="request">The round and the filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The head and the rows, or why there is no sheet.</returns>
    private async Task<Result<(AcquaintanceSheetDto Sheet, IReadOnlyList<IReadOnlyList<object?>> Rows)>> ReadAsync(PrintAcquaintanceSheetQuery request, CancellationToken cancellationToken)
    {
        var sheet = await sheets.HandleAsync(new GetAcquaintanceSheetQuery(request.DocumentId, request.RoundId), cancellationToken);
        if (!sheet.IsSuccess)
        {
            return sheet.Error;
        }

        var max = limits.RowsOf(ReportFormat.Pdf);
        var people = await ListAcquaintanceEntriesHandler.Select(db, request.RoundId, request.UnitId, request.State)
            .AsNoTracking()
            .Take(max + 1)
            .Select(static e => new
            {
                Name = e.Member!.LastName + " " + e.Member.FirstName + (e.Member.MiddleName != null ? " " + e.Member.MiddleName : string.Empty),
                e.Position,
                e.UnitName,
                e.AcknowledgedAt,
                Serial = e.Signature != null ? e.Signature.CertificateSerialNumber : null,
                Issuer = e.Signature != null ? e.Signature.CertificateIssuer : null,
            })
            .ToListAsync(cancellationToken);
        if (people.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        var isSigned = sheet.Value.Round.RequiresSignature;
        IReadOnlyList<IReadOnlyList<object?>> rows = people.ConvertAll(IReadOnlyList<object?> (p) =>
        {
            List<object?> cells =
            [
                p.Name,
                StoredText.Display(p.Position) ?? None,
                p.UnitName ?? None,
                p.AcknowledgedAt is { } moment ? ReportValues.Moment(moment) : Texts.T("Ще не ознайомлено"),
            ];
            if (isSigned)
            {
                cells.Add(p.Serial is null ? None : $"{p.Issuer} {p.Serial}".Trim());
            }

            return cells;
        });
        return (sheet.Value, rows);
    }
}
