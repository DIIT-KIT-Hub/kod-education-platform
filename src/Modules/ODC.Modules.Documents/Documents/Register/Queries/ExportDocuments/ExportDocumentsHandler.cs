using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;

/// <summary>
/// Builds the file of what the register shows the user, with a document being corrected as they were sent it, and
/// audits the export with its filters (never the searched text).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="register">The filters of the register.</param>
/// <param name="visibility">Why the user sees documents (a guest exports nothing).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportDocumentsHandler(
    OrganizationDbContext db,
    DocumentRegister register,
    DocumentVisibility visibility,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<ExportDocumentsQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The most documents of one file.
    /// </summary>
    public const int MaxRows = 10_000;

    /// <summary>
    /// The error code of an export of more documents than a file takes.
    /// </summary>
    public const string TooLargeErrorCode = "export_too_large";

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return DocumentRegister.NotForGuests();
        }

        var found = await register.FindAsync(request.Filter, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        // One row more than the file takes tells that there are too many, without counting them all.
        var withheld = found.Value.Withheld;
        var all = db.Documents;
        var documents = await found.Value.Documents
            .Take(MaxRows + 1)
            .Select(d => new
            {
                d.Id,
                d.RegistrationNumber,
                IsWithheld = withheld.Contains(d.Id),
                Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title,
                TypeName = withheld.Contains(d.Id) ? d.SentVersion!.DocumentType!.Name : d.DocumentType!.Name,
                IsBuiltInType = withheld.Contains(d.Id) ? d.SentVersion!.DocumentType!.IsBuiltIn : d.DocumentType!.IsBuiltIn,
                d.Fields,
                d.Status,
                d.Origin,
                Author = d.Author!.LastName + " " + d.Author.FirstName + (d.Author.MiddleName != null ? " " + d.Author.MiddleName : string.Empty),
                Unit = withheld.Contains(d.Id) ? d.SentVersion!.OrganizationUnit!.Name : d.OrganizationUnit!.Name,
                d.CreatedAt,
                d.SubmittedAt,
                d.CompletedAt,
                DueAt = d.Signers.Where(static s => s.Status == SignerStatus.Pending).Select(static s => s.DueAt)
                    .Concat(d.InvitedSigners.Where(static i => i.Status == SignerStatus.Pending).Select(static i => i.DueAt))
                    .Min()
                    ?? all.Where(a => a.PackageId == d.Id).SelectMany(static a => a.Signers).Where(static s => s.Status == SignerStatus.Pending).Min(static s => s.DueAt),

                // Whoever sees the document as it was sent is not told of the annexes its author is adding.
                Annexes = withheld.Contains(d.Id) ? all.Count(a => a.PackageId == d.Id && a.SubmittedAt != null) : d.AnnexCount,
            })
            .ToListAsync(cancellationToken);
        if (documents.Count > MaxRows)
        {
            return Error.Validation(Texts.T("Знайдено понад {0} документів. Звузьте відбір, щоб експортувати їх частинами.", MaxRows), TooLargeErrorCode);
        }

        var current = documents.Where(static d => !d.IsWithheld).Select(static d => d.Id).ToList();
        var corrected = documents.Where(static d => d.IsWithheld).Select(static d => d.Id).ToList();
        var routes = await db.DocumentSigners.AsNoTracking()
            .Where(s => current.Contains(s.DocumentId))
            .OrderBy(static s => s.Order)
            .Select(static s => new { s.DocumentId, Name = s.User!.LastName + " " + s.User.FirstName, s.Status, Actor = s.ActedBy != null ? s.ActedBy.LastName + " " + s.ActedBy.FirstName : null })
            .ToListAsync(cancellationToken);
        if (corrected.Count > 0)
        {
            routes.AddRange(await db.SentVersions.AsNoTracking()
                .Where(v => corrected.Contains(v.DocumentId))
                .SelectMany(static v => v.Signers, static (v, s) => new { v.DocumentId, s.Order, Name = s.User!.LastName + " " + s.User.FirstName, s.Status, Actor = s.ActedBy != null ? s.ActedBy.LastName + " " + s.ActedBy.FirstName : null })
                .OrderBy(static s => s.Order)
                .Select(static s => new { s.DocumentId, s.Name, s.Status, s.Actor })
                .ToListAsync(cancellationToken));
        }

        var invited = await db.Set<InvitedSigner>().AsNoTracking()
            .Where(s => current.Contains(s.DocumentId))
            .OrderBy(static s => s.Order)
            .Select(static s => new { s.DocumentId, s.Name, s.Status, Actor = (string?)null })
            .ToListAsync(cancellationToken);
        routes.AddRange(invited);
        if (corrected.Count > 0)
        {
            routes.AddRange(await db.SentVersions.AsNoTracking()
                .Where(v => corrected.Contains(v.DocumentId))
                .SelectMany(static v => v.InvitedSigners, static (v, s) => new { v.DocumentId, s.Order, s.Name, s.Status })
                .OrderBy(static s => s.Order)
                .Select(static s => new { s.DocumentId, s.Name, s.Status, Actor = (string?)null })
                .ToListAsync(cancellationToken));
        }

        // What the author is writing now is never exported for whoever sees the document as it was sent.
        var sentFields = corrected.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<DocumentFieldValue>>()
            : await db.SentVersions.AsNoTracking()
                .Where(v => corrected.Contains(v.DocumentId))
                .Select(static v => new { v.DocumentId, v.Fields })
                .ToDictionaryAsync(static v => v.DocumentId, static v => v.Fields, cancellationToken);
        var tags = await register.GetTagsAsync(documents.ConvertAll(static d => d.Id), withheld, cancellationToken);
        var counterparties = await register.GetCounterpartiesAsync(documents.ConvertAll(static d => d.Id), withheld, cancellationToken);
        var participants = routes.ToLookup(static s => s.DocumentId, static s => s.Actor is null ? $"{s.Name} — {NameOf(s.Status)}" : $"{s.Name} — {NameOf(s.Status)} ({s.Actor})");
        string[] headers =
        [
            Texts.T("Номер"),
            Texts.T("Назва"),
            Texts.T("Вид документа"),
            Texts.T("Статус"),
            Texts.T("Автор"),
            Texts.T("Підрозділ"),
            Texts.T("Створено"),
            Texts.T("Надіслано на підписання"),
            Texts.T("Завершено"),
            Texts.T("Строк"),
            Texts.T("Учасники"),
            Texts.T("Поля"),
            Texts.T("Теги"),
            Texts.T("Контрагенти"),
            Texts.T("Додатків"),
            Texts.T("Походження"),
        ];
        var rows = documents.Select(IReadOnlyList<string?> (d) =>
        [
            d.RegistrationNumber,
            d.Title,
            DocumentTypeNames.Display(d.TypeName, d.IsBuiltInType),
            NameOf(d.Status),
            d.Author,
            d.Unit,
            Moment(d.CreatedAt),
            Moment(d.SubmittedAt),
            Moment(d.CompletedAt),
            Moment(d.DueAt),
            string.Join("; ", participants[d.Id]),
            FieldsOf(d.IsWithheld ? sentFields.GetValueOrDefault(d.Id) : d.Fields),
            string.Join(", ", tags[d.Id]),
            string.Join("; ", counterparties[d.Id]),
            d.Annexes.ToString(CultureInfo.InvariantCulture),
            d.Origin == DocumentOrigin.Imported ? Texts.In("document-origin", "Імпортовано") : Texts.In("document-origin", "Створено в кабінеті"),
        ]);

        var content = RegisterSheet.Write(request.Format, Texts.T("Документи"), headers, rows);
        audit.Add(AuditActions.DocumentsExported, details: Describe(request, documents.Count));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"documents-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}");
        return request.Format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    /// <summary>
    /// What the audit entry says of an export: how many documents, the format and the filters; that a text was searched
    /// for, never the text.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="count">How many documents the file has.</param>
    /// <returns>The details.</returns>
    private static string Describe(ExportDocumentsQuery request, int count)
    {
        var filter = request.Filter;
        List<string> parts = [string.Create(CultureInfo.InvariantCulture, $"Експортовано документів: {count} ({request.Format})")];
        Add("розділ", filter.Scope);
        Add("стан", filter.Status);
        Add("вид", filter.TypeId);
        Add("тегів", filter.Tags is { Length: > 0 } wanted ? wanted.Length : (int?)null);
        Add("від", filter.CreatedFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("до", filter.CreatedTo?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("автор", filter.AuthorId);
        Add("підрозділ", filter.UnitId);
        Add("учасник", filter.ParticipantId);
        Add("контрагент", filter.CounterpartyId);
        Add("справа", filter.CaseFileId);
        Add("підписані мною цього місяця", filter.SignedThisMonth == true ? "так" : null);
        Add("прострочені", filter.Overdue == true ? "так" : null);
        Add("з моїми дорученнями", filter.WithMyResolutions == true ? "так" : null);
        Add("додатки окремо", filter.ShowAnnexes == true ? "так" : null);
        Add("походження", filter.Origin);
        Add("пошук", filter.Search is null ? null : "так");
        Add("пошук у тексті", filter.Search is not null && filter.Content == true ? "так" : null);
        return string.Join("; ", parts);

        void Add(string name, object? value)
        {
            if (value is not null)
            {
                parts.Add($"{name}: {value}");
            }
        }
    }

    /// <summary>
    /// A moment in Kyiv time.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Moment(DateTimeOffset? moment)
        => moment is { } value ? TimeZoneInfo.ConvertTime(value, KyivTime.Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// The values of the own fields in one cell: each with its label.
    /// </summary>
    /// <param name="fields">The values.</param>
    /// <returns>The text.</returns>
    private static string FieldsOf(IReadOnlyList<DocumentFieldValue>? fields)
        => string.Join("; ", (fields ?? []).Select(static f => $"{f.Label}: {DocumentFields.Display(f)}"));

    /// <summary>
    /// The name of a state of a document in the language of the interface.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The name.</returns>
    private static string NameOf(DocumentStatus status) => status switch
    {
        DocumentStatus.Draft => Texts.In("document-status", "Чернетка"),
        DocumentStatus.InSigning => Texts.In("document-status", "На розгляді"),
        DocumentStatus.Signed => Texts.In("document-status", "Підписано"),
        DocumentStatus.Approved => Texts.In("document-status", "Погоджено"),
        DocumentStatus.Rejected => Texts.In("document-status", "Відхилено"),
        DocumentStatus.Annulled => Texts.In("document-status", "Анульовано"),
        _ => Texts.In("document-status", "В архіві"),
    };

    /// <summary>
    /// The name of what a participant decided in the language of the interface.
    /// </summary>
    /// <param name="status">The decision.</param>
    /// <returns>The name.</returns>
    private static string NameOf(SignerStatus status) => status switch
    {
        SignerStatus.Signed => Texts.In("signer-status", "підписано"),
        SignerStatus.Approved => Texts.In("signer-status", "погоджено"),
        SignerStatus.Acknowledged => Texts.In("signer-status", "ознайомлено"),
        SignerStatus.Informed => Texts.In("signer-status", "копію надіслано"),
        SignerStatus.Rejected => Texts.In("signer-status", "відмова"),
        SignerStatus.Superseded => Texts.In("signer-status", "виконано іншим учасником"),
        _ => Texts.In("signer-status", "очікується"),
    };
}
