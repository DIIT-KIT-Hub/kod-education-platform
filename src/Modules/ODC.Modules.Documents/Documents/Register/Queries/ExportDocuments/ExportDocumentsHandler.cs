using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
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
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportDocumentsHandler(
    OrganizationDbContext db,
    DocumentRegister register,
    DocumentVisibility visibility,
    ReportExports exports,
    IAuditLogger audit) : IRequestHandler<ExportDocumentsQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return DocumentRegister.NotForGuests();
        }

        return await exports.MakeAsync(
            db,
            request.Format,
            "documents",
            (rows, token) => ReadAsync(request, rows, token),
            count => audit.Add(AuditActions.DocumentsExported, details: Describe(request, count)),
            cancellationToken);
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
    /// The values of the own fields in one cell: each with its label.
    /// </summary>
    /// <param name="fields">The values.</param>
    /// <returns>The text.</returns>
    private static string FieldsOf(IReadOnlyList<DocumentFieldValue>? fields)
        => string.Join("; ", (fields ?? []).Select(static f => $"{f.Label}: {DocumentFields.Display(f)}"));

    /// <summary>
    /// The name of where a document comes from.
    /// </summary>
    /// <param name="origin">The origin.</param>
    /// <returns>The name.</returns>
    private static string NameOf(DocumentOrigin origin)
        => origin == DocumentOrigin.Imported ? Texts.In("document-origin", "Імпортовано") : Texts.In("document-origin", "Створено в кабінеті");

    /// <summary>
    /// The name of a section of the register.
    /// </summary>
    /// <param name="scope">The section.</param>
    /// <returns>The name.</returns>
    private static string NameOf(DocumentScope scope) => scope switch
    {
        DocumentScope.AwaitingMe => Texts.T("Очікують на мене"),
        DocumentScope.Authored => Texts.T("Створені мною"),
        DocumentScope.Involved => Texts.T("Я в маршруті"),
        DocumentScope.SignedByMe => Texts.T("Підписані мною"),
        DocumentScope.Archive => Texts.T("Архів"),
        _ => Texts.T("Усі доступні"),
    };

    /// <summary>
    /// The columns of the file.
    /// </summary>
    /// <returns>The columns.</returns>
    private static ReportColumn[] Columns() =>
    [
        new(Texts.T("Номер"), ReportColumnKind.Code),
        new(Texts.T("Назва"), Weight: 2),
        new(Texts.T("Вид документа")),
        new(Texts.T("Статус")),
        new(Texts.T("Автор")),
        new(Texts.T("Підрозділ"), IsDetail: true),
        new(Texts.T("Створено"), ReportColumnKind.Moment),
        new(Texts.T("Надіслано на підписання"), ReportColumnKind.Moment, IsDetail: true),
        new(Texts.T("Завершено"), ReportColumnKind.Moment, IsDetail: true),
        new(Texts.T("Строк"), ReportColumnKind.Moment),
        new(Texts.T("Учасники"), Weight: 2),
        new(Texts.T("Поля"), Weight: 2, IsDetail: true),
        new(Texts.T("Теги"), IsDetail: true),
        new(Texts.T("Контрагенти"), IsDetail: true),
        new(Texts.T("Додатків"), ReportColumnKind.Number, IsDetail: true),
        new(Texts.T("Походження"), IsDetail: true),
    ];

    /// <summary>
    /// Reads the documents of the file.
    /// </summary>
    /// <param name="request">The filters and the sorting of the register, and the format.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(ExportDocumentsQuery request, ReportRows rows, CancellationToken cancellationToken)
    {
        var filter = request.Filter;
        var found = await register.FindAsync(filter, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var keys = found.Value.Documents.Select(static d => d.Id);
        var tooLong = await exports.ReadInPartsAsync(keys, request.Format, (part, token) => AddAsync(part, found.Value.Withheld, rows, token), cancellationToken);
        return tooLong is not null
            ? tooLong
            : new ReportTable(Texts.T("Документи"), Columns(), rows, await GetFactsAsync(filter, rows.Count > 0, cancellationToken));
    }

    /// <summary>
    /// Adds the rows of some documents in their order.
    /// </summary>
    /// <param name="ids">The documents.</param>
    /// <param name="withheld">Those the user sees as they were sent.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(Guid[] ids, IQueryable<Guid> withheld, ReportRows rows, CancellationToken cancellationToken)
    {
        var all = db.Documents;
        var documents = await db.Documents.AsNoTracking()
            .Where(d => ids.Contains(d.Id))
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
            .ToDictionaryAsync(static d => d.Id, cancellationToken);
        var current = documents.Values.Where(static d => !d.IsWithheld).Select(static d => d.Id).ToList();
        var corrected = documents.Values.Where(static d => d.IsWithheld).Select(static d => d.Id).ToList();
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
        var tags = await register.GetTagsAsync(ids, withheld, cancellationToken);
        var counterparties = await register.GetCounterpartiesAsync(ids, withheld, cancellationToken);
        var participants = routes.ToLookup(static s => s.DocumentId, static s => s.Actor is null ? $"{s.Name} — {DocumentNames.Of(s.Status)}" : $"{s.Name} — {DocumentNames.Of(s.Status)} ({s.Actor})");
        foreach (var d in ids.Select(id => documents[id]))
        {
            rows.Add([
                d.RegistrationNumber,
                d.Title,
                DocumentTypeNames.Display(d.TypeName, d.IsBuiltInType),
                DocumentNames.Of(d.Status),
                d.Author,
                d.Unit,
                d.CreatedAt,
                d.SubmittedAt,
                d.CompletedAt,
                d.DueAt,
                string.Join("; ", participants[d.Id]),
                FieldsOf(d.IsWithheld ? sentFields.GetValueOrDefault(d.Id) : d.Fields),
                string.Join(", ", tags[d.Id]),
                string.Join("; ", counterparties[d.Id]),
                d.Annexes,
                NameOf(d.Origin),
            ]);
        }
    }

    /// <summary>
    /// The filters in words.
    /// </summary>
    /// <param name="filter">The filters.</param>
    /// <param name="hasFound">Whether they found anything.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts.</returns>
    private async Task<IReadOnlyList<ReportFact>> GetFactsAsync(ListDocumentsQuery filter, bool hasFound, CancellationToken cancellationToken)
    {
        var names = new FilterNames(db, hasFound);
        return new ReportFactList()
            .Add(Texts.T("Розділ"), NameOf(filter.Scope ?? DocumentScope.Accessible))
            .Add(Texts.T("Статус"), filter.Status is { } status ? DocumentNames.Of(status) : null)
            .Add(Texts.T("Вид документа"), await names.OfTypeAsync(filter.TypeId, cancellationToken))
            .AddPeriod(Texts.T("Створено"), filter.CreatedFrom, filter.CreatedTo)
            .Add(Texts.T("Автор"), await names.OfPersonAsync(filter.AuthorId, cancellationToken))
            .Add(Texts.T("Підрозділ"), await names.OfUnitAsync(filter.UnitId, cancellationToken))
            .Add(Texts.T("У маршруті"), await names.OfPersonAsync(filter.ParticipantId, cancellationToken))
            .Add(Texts.T("Контрагент"), await names.OfCounterpartyAsync(filter.CounterpartyId, cancellationToken))
            .Add(Texts.T("Справа"), await names.OfCaseFileAsync(filter.CaseFileId, cancellationToken))
            .Add(Texts.T("Теги"), filter.Tags is { Length: > 0 } tags ? string.Join(", ", tags) : null)
            .Add(Texts.T("Походження"), filter.Origin is { } origin ? NameOf(origin) : null)
            .AddFlag(Texts.T("Підписані мною цього місяця"), filter.SignedThisMonth)
            .AddFlag(Texts.T("Прострочені"), filter.Overdue)
            .AddFlag(Texts.T("З моїми дорученнями"), filter.WithMyResolutions)
            .AddFlag(Texts.T("Додатки окремо"), filter.ShowAnnexes)
            .AddSearch(filter.Search)
            .Items;
    }
}
