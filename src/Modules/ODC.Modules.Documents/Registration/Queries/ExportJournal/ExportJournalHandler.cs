using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.ExportJournal;

/// <summary>
/// Builds the file of what the page of the book shows the user and audits the export with its filters (never what was
/// searched for).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="journals">Whose books the user reads.</param>
/// <param name="book">Reads the book.</param>
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportJournalHandler(
    OrganizationDbContext db,
    RegistrationJournalDesk journals,
    JournalBook book,
    ReportLimits limits,
    IReportWriter writer,
    IAuditLogger audit) : IRequestHandler<ExportJournalQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportJournalQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var readable = await journals.GetReadableAsync(cancellationToken);
        if (readable.Find(j => j.Id == request.JournalId) is not { } journal)
        {
            return RegistrationJournalDesk.NotFound();
        }

        var export = request.Export;
        var format = export.Format!.Value;

        // Everything is read first, at one moment; the file is written after the read ended.
        var max = limits.RowsOf(format);
        var table = await ModelRules.InSnapshotAsync(db, token => ReadAsync(journal.Id, journal.Name, export, max, token), cancellationToken);
        if (!table.IsSuccess)
        {
            return table.Error;
        }

        var file = await writer.WriteAsync(table.Value, format, "journal", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(AuditActions.RegistrationBookExported, nameof(RegistrationJournal), journal.Id.ToString(), Describe(journal.Name, export, table.Value.Rows.Count));
        await db.SaveChangesAsync(cancellationToken);
        return file;
    }

    /// <summary>
    /// What the audit entry says of an export: that something was searched for, never what.
    /// </summary>
    /// <param name="journal">The name of the journal.</param>
    /// <param name="export">The filters.</param>
    /// <param name="count">How many lines the file has.</param>
    /// <returns>The details.</returns>
    private static string Describe(string journal, JournalExportRequestDto export, int count)
    {
        List<string> parts = [string.Create(CultureInfo.InvariantCulture, $"«{journal}», записів: {count} ({export.Format})")];
        if (export.From is { } from)
        {
            parts.Add($"від: {from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        }

        if (export.To is { } to)
        {
            parts.Add($"до: {to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        }

        if (!string.IsNullOrWhiteSpace(export.Correspondent))
        {
            parts.Add("за кореспондентом");
        }

        if (!string.IsNullOrWhiteSpace(export.Search))
        {
            parts.Add("з пошуком");
        }

        return string.Join("; ", parts);
    }

    /// <summary>
    /// Who registered the document of a line.
    /// </summary>
    /// <param name="entry">The line.</param>
    /// <returns>The person, the cabinet itself, or nothing when the line is withheld.</returns>
    private static string? RegistrarOf(JournalEntryDto entry) => entry.IsWithheld ? null : entry.Registrar ?? Texts.T("Автоматично");

    /// <summary>
    /// The name of a way in the language of the interface.
    /// </summary>
    /// <param name="way">The way.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    private static string? NameOf(CorrespondenceWay? way) => way switch
    {
        null => null,
        CorrespondenceWay.Email => Texts.In("correspondence-way", "Електронна пошта"),
        CorrespondenceWay.Post => Texts.In("correspondence-way", "Пошта"),
        CorrespondenceWay.Courier => Texts.In("correspondence-way", "Кур'єр"),
        CorrespondenceWay.InPerson => Texts.In("correspondence-way", "Особисто"),
        CorrespondenceWay.ElectronicSystem => Texts.In("correspondence-way", "Система електронної взаємодії"),
        _ => Texts.In("correspondence-way", "Інший спосіб"),
    };

    /// <summary>
    /// Reads the lines of the file.
    /// </summary>
    /// <param name="journalId">The journal.</param>
    /// <param name="journal">Its name.</param>
    /// <param name="export">The filters.</param>
    /// <param name="max">The most rows of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(Guid journalId, string journal, JournalExportRequestDto export, int max, CancellationToken cancellationToken)
    {
        // One line more than the file takes tells that there are too many, without counting them all.
        var found = await book.FindAsync(journalId, new JournalBookFilter(export.From, export.To, export.Correspondent, export.Search, Descending: false), cancellationToken);
        var lines = await found.Take(max + 1).ToListAsync(cancellationToken);
        if (lines.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        ReportColumn[] columns =
        [
            new(Texts.T("Індекс"), ReportColumnKind.Code),
            new(Texts.T("Дата реєстрації"), ReportColumnKind.Day),
            new(Texts.T("Кореспондент"), Weight: 1.5),
            new(Texts.T("Номер кореспондента"), ReportColumnKind.Code),
            new(Texts.T("Дата кореспондента"), ReportColumnKind.Day),
            new(Texts.T("Короткий зміст"), Weight: 2),
            new(Texts.T("Спосіб надходження або надсилання")),
            new(Texts.T("Статус")),
            new(Texts.T("Зареєстрував")),
        ];
        var entries = await book.ReadAsync(lines, cancellationToken);
        List<IReadOnlyList<object?>> rows = [];
        foreach (var entry in entries)
        {
            rows.Add([
                entry.Index,
                entry.RegisteredOn,
                entry.Correspondent,
                entry.CorrespondentNumber,
                entry.CorrespondentDate,
                entry.IsWithheld ? Texts.T("Документ недоступний для перегляду") : entry.Summary ?? entry.Title,
                NameOf(entry.Way),
                entry.Status is { } status ? DocumentNames.Of(status) : null,
                RegistrarOf(entry),
            ]);
        }

        // Of the correspondent only that they were filtered by: the entered text may be a part of a person's name.
        var facts = new ReportFactList()
            .Add(Texts.T("Журнал"), journal)
            .AddPeriod(Texts.T("Зареєстровано"), export.From, export.To)
            .AddFlag(Texts.T("Відбір за кореспондентом"), !string.IsNullOrWhiteSpace(export.Correspondent))
            .AddSearch(export.Search)
            .Items;
        return new ReportTable(Texts.T("Журнал реєстрації"), columns, rows, facts);
    }
}
