using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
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
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportJournalHandler(OrganizationDbContext db, RegistrationJournalDesk journals, JournalBook book, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<ExportJournalQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The most lines of one file.
    /// </summary>
    public const int MaxRows = 10_000;

    /// <summary>
    /// The error code of an export of more lines than a file takes.
    /// </summary>
    public const string TooLargeErrorCode = "export_too_large";

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportJournalQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var readable = await journals.GetReadableAsync(cancellationToken);
        if (readable.Find(j => j.Id == request.JournalId) is not { } journal)
        {
            return RegistrationJournalDesk.NotFound();
        }

        // One line more than the file takes tells that there are too many, without counting them all.
        var export = request.Export;
        var found = await book.FindAsync(journal.Id, new JournalBookFilter(export.From, export.To, export.Correspondent, export.Search, Descending: false), cancellationToken);
        var lines = await found.Take(MaxRows + 1).ToListAsync(cancellationToken);
        if (lines.Count > MaxRows)
        {
            return Error.Validation(Texts.T("Знайдено понад {0} записів. Звузьте відбір, щоб експортувати їх частинами.", MaxRows), TooLargeErrorCode);
        }

        string[] headers =
        [
            Texts.T("Індекс"),
            Texts.T("Дата реєстрації"),
            Texts.T("Кореспондент"),
            Texts.T("Номер кореспондента"),
            Texts.T("Дата кореспондента"),
            Texts.T("Короткий зміст"),
            Texts.T("Спосіб надходження або надсилання"),
            Texts.T("Статус"),
            Texts.T("Зареєстрував"),
        ];
        var entries = await book.ReadAsync(lines, cancellationToken);
        var rows = entries.Select(static IReadOnlyList<string?> (e) =>
        [
            e.Index,
            Day(e.RegisteredOn),
            e.Correspondent,
            e.CorrespondentNumber,
            Day(e.CorrespondentDate),
            e.IsWithheld ? Texts.T("Документ недоступний для перегляду") : e.Summary ?? e.Title,
            NameOf(e.Way),
            NameOf(e.Status),
            RegistrarOf(e),
        ]);
        var format = export.Format!.Value;
        var content = RegisterSheet.Write(format, Texts.T("Журнал реєстрації"), headers, rows);
        audit.Add(AuditActions.RegistrationBookExported, nameof(RegistrationJournal), journal.Id.ToString(), Describe(journal.Name, export, lines.Count));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"journal-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}");
        return format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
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
    /// A day as the book writes it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Day(DateOnly? day) => day?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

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
    /// The name of a state of a document in the language of the interface.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    private static string? NameOf(DocumentStatus? status) => status switch
    {
        null => null,
        DocumentStatus.Draft => Texts.In("document-status", "Чернетка"),
        DocumentStatus.InSigning => Texts.In("document-status", "На розгляді"),
        DocumentStatus.Signed => Texts.In("document-status", "Підписано"),
        DocumentStatus.Approved => Texts.In("document-status", "Погоджено"),
        DocumentStatus.Rejected => Texts.In("document-status", "Відхилено"),
        DocumentStatus.Annulled => Texts.In("document-status", "Анульовано"),
        _ => Texts.In("document-status", "В архіві"),
    };
}
