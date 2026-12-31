using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Persistence;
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
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportJournalHandler(
    OrganizationDbContext db,
    RegistrationJournalDesk journals,
    JournalBook book,
    ReportExports exports,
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

        return await exports.MakeAsync(
            db,
            format,
            "journal",
            (rows, token) => ReadAsync(journal.Id, journal.Name, export, rows, token),
            count => audit.Add(AuditActions.RegistrationBookExported, nameof(RegistrationJournal), journal.Id.ToString(), Describe(journal.Name, export, count)),
            cancellationToken);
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
    /// What the document of a line is about, as the page of the journal says it: one that was destroyed is known by the act.
    /// </summary>
    /// <param name="entry">The line.</param>
    /// <returns>The text.</returns>
    private static string? SummaryOf(JournalEntryDto entry)
    {
        if (entry.DestructionAct is { } act)
        {
            return Texts.T("Знищено за актом {0}", act);
        }

        return entry.IsWithheld ? Texts.T("Документ недоступний для перегляду") : entry.Summary ?? entry.Title;
    }

    /// <summary>
    /// Reads the lines of the file.
    /// </summary>
    /// <param name="journalId">The journal.</param>
    /// <param name="journal">Its name.</param>
    /// <param name="export">The filters.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(Guid journalId, string journal, JournalExportRequestDto export, ReportRows rows, CancellationToken cancellationToken)
    {
        var found = await book.FindAsync(journalId, new JournalBookFilter(export.From, export.To, export.Correspondent, export.Search, Descending: false), cancellationToken);
        var tooLong = await exports.ReadInPartsAsync(found.Select(static r => r.DocumentId), export.Format!.Value, (part, token) => AddAsync(journalId, part, rows, token), cancellationToken);
        if (tooLong is not null)
        {
            return tooLong;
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

        // Of the correspondent only that they were filtered by: the entered text may be a part of a person's name.
        var facts = new ReportFactList()
            .Add(Texts.T("Журнал"), journal)
            .AddPeriod(Texts.T("Зареєстровано"), export.From, export.To)
            .AddFlag(Texts.T("Відбір за кореспондентом"), !string.IsNullOrWhiteSpace(export.Correspondent))
            .AddSearch(export.Search)
            .Items;
        return new ReportTable(Texts.T("Журнал реєстрації"), columns, rows, facts);
    }

    /// <summary>
    /// Adds the rows of some lines in their order.
    /// </summary>
    /// <param name="journalId">The journal.</param>
    /// <param name="documents">The documents of the lines: a document stands in a journal once.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(Guid journalId, Guid[] documents, ReportRows rows, CancellationToken cancellationToken)
    {
        var lines = await db.DocumentRegistrations.AsNoTracking()
            .Where(r => r.JournalId == journalId && documents.Contains(r.DocumentId))
            .OrderBy(static r => r.Year)
            .ThenBy(static r => r.Number)
            .ToListAsync(cancellationToken);
        foreach (var entry in await book.ReadAsync(lines, cancellationToken))
        {
            rows.Add([
                entry.Index,
                entry.RegisteredOn,
                entry.Correspondent,
                entry.CorrespondentNumber,
                entry.CorrespondentDate,
                SummaryOf(entry),
                NameOf(entry.Way),
                entry.Status is { } status ? DocumentNames.Of(status) : null,
                RegistrarOf(entry),
            ]);
        }
    }
}
