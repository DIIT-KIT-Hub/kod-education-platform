using System.Globalization;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;

/// <summary>
/// Handles <see cref="ImportDocumentsCommand"/>: the files one after another, each accepted or refused by itself. The files
/// are inspected anew when the documents are created: what a trial found is never taken from the browser.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">Where the permission to import counts.</param>
/// <param name="desk">The document rules.</param>
/// <param name="types">The types of documents.</param>
/// <param name="counterparties">The counterparties.</param>
/// <param name="importer">Inspects and registers.</param>
/// <param name="limits">The files of a person a day.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class ImportDocumentsHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    IAccessScope accessScope,
    DocumentService desk,
    DocumentTypeService types,
    CounterpartyDesk counterparties,
    SignedDocumentImporter importer,
    ImportLimits limits,
    IAuditLogger audit) : IRequestHandler<ImportDocumentsCommand, Result<ImportReportDto>>
{
    /// <inheritdoc />
    public async Task<Result<ImportReportDto>> HandleAsync(ImportDocumentsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (request.Files.Count is 0 or > ImportDocumentsCommand.MaxFiles)
        {
            return Error.Validation(Texts.T("Додайте від 1 до {0} файлів.", ImportDocumentsCommand.MaxFiles));
        }

        var items = ReadItems(request);
        if (!items.IsSuccess)
        {
            return items.Error;
        }

        // The permission counts where a position grants it: importing in one organization opens nothing in a nested other one.
        var unit = (await desk.GetAuthorUnitsAsync(cancellationToken)).FirstOrDefault(u => u.Id == request.OrganizationUnitId);
        if (unit is null || !(await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Import, cancellationToken)).Contains(unit.Id))
        {
            return Error.Validation(Texts.T("Оберіть підрозділ, до якого Ви належите."));
        }

        var details = new List<ImportDetails>();
        foreach (var item in items.Value)
        {
            var checkedItem = await CheckAsync(request, item, me, unit.Code, cancellationToken);
            if (!checkedItem.IsSuccess)
            {
                return checkedItem.Error;
            }

            details.Add(checkedItem.Value);
        }

        if (request.Commit && limits.Count(me, items.Value.Count) is { IsSuccess: false } tooMany)
        {
            return tooMany.Error;
        }

        var report = new List<ImportedFileDto>();
        var digests = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (item, detail) in items.Value.Zip(details))
        {
            var (line, error) = await ImportAsync(request, item, detail, digests, cancellationToken);

            // Nothing was created yet: a server that cannot check now is told as such, and the whole request tried again.
            if (error is { Type: ErrorType.Unavailable } && report.TrueForAll(static l => l.DocumentId is null))
            {
                return error;
            }

            report.Add(line);
        }

        var refused = report.Where(static l => l.ErrorCode is not null).ToList();
        if (request.Commit && refused.Count > 0)
        {
            var codes = refused.GroupBy(static l => l.ErrorCode).OrderBy(static g => g.Key, StringComparer.Ordinal).Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}: {g.Count()}"));
            audit.Add(AuditActions.DocumentImportRefused, nameof(Document), details: string.Join(", ", codes), trail: AuditTrail.Organization);
            await db.SaveChangesAsync(cancellationToken);
        }

        return new ImportReportDto(request.Commit, report.Count - refused.Count, refused.Count, report);
    }

    /// <summary>
    /// The documents of a request: as the person paired the files, else by the names. A file is one document at most.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The documents, or why the pairing is refused.</returns>
    private static Result<List<ImportItemInputDto>> ReadItems(ImportDocumentsCommand request)
    {
        var items = request.Items ?? [];
        if (items.Count == 0)
        {
            var pairs = ImportPairing.Pair(request.Files.Select(static f => Path.GetFileName(f.FileName)).ToList());
            return pairs.ConvertAll(static p => new ImportItemInputDto { File = p.Signed, Original = p.Original });
        }

        var places = items.SelectMany(static i => new[] { i.File, i.Original }).OfType<int>().ToList();
        if (places.Exists(p => p < 0 || p >= request.Files.Count) || places.Distinct().Count() != places.Count)
        {
            return Error.Validation(Texts.T("Кожен файл може належати лише одному документу. Перевірте пари файлів."), "import_pairing");
        }

        return items.ToList();
    }

    /// <summary>
    /// A line of a refused file.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>Both.</returns>
    private static (ImportedFileDto Line, Error? Error) Refuse(ImportedFileDto line, Error error)
        => (line with { ErrorCode = error.Code, Error = error.Message }, error);

    /// <summary>
    /// Checks what a document is registered with, before any file is read.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="item">The document.</param>
    /// <param name="me">Who imports.</param>
    /// <param name="unitCode">The code of the unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The details, or the mistake.</returns>
    private async Task<Result<ImportDetails>> CheckAsync(ImportDocumentsCommand request, ImportItemInputDto item, Guid me, string unitCode, CancellationToken cancellationToken)
    {
        var type = await types.FindForDocumentAsync(item.TypeId ?? request.DocumentTypeId ?? BuiltInDocumentTypes.Other, current: null, cancellationToken);
        if (!type.IsSuccess)
        {
            return type.Error;
        }

        if (await counterparties.CheckForDocumentAsync(item.CounterpartyIds, [], cancellationToken) is { } unknown)
        {
            return unknown;
        }

        return await DomainErrors.RunGuardedAsync(() =>
        {
            // A trial tells what the files hold, often before anybody filled in the form: what is given is checked, and what the
            // type requires is asked for once the document is created, as of every other one.
            IReadOnlyList<DocumentFieldDefinition> asked = request.Commit ? type.Value.Fields : [.. type.Value.Fields.Select(static f => f with { IsRequired = false })];
            var fields = DocumentFields.Read(asked, DocumentFieldInputDto.Read(item.Fields));
            var tags = DocumentTag.Read(item.Tags);
            Result<ImportDetails> read = new ImportDetails(me, request.OrganizationUnitId, unitCode, type.Value, item.Title, item.DocumentDate, fields, tags, item.CounterpartyIds);
            return Task.FromResult(read);
        });
    }

    /// <summary>
    /// Inspects a file and, unless it is a trial, creates its document.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="item">The document.</param>
    /// <param name="details">What it is registered with.</param>
    /// <param name="digests">The files of this request seen so far.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The line of the report, with the error of a refusal.</returns>
    private async Task<(ImportedFileDto Line, Error? Error)> ImportAsync(ImportDocumentsCommand request, ImportItemInputDto item, ImportDetails details, HashSet<string> digests, CancellationToken cancellationToken)
    {
        var signed = request.Files[item.File];
        var original = item.Original is { } place ? request.Files[place] : null;
        var line = new ImportedFileDto(item.File, Path.GetFileName(signed.FileName), item.Original, null, null, null, [], [], null, null);
        var inspected = await importer.InspectAsync(signed, original, cancellationToken);
        if (!inspected.IsSuccess)
        {
            return Refuse(line, inspected.Error);
        }

        var draft = inspected.Value;
        line = line with
        {
            Format = draft.Container.Format,
            Contents = draft.Describe(),
            Signatures = [.. draft.Container.Signatures.Select(static s => ImportedSignatureDto.Of(s))],
        };
        if (!digests.Add(draft.Sha256))
        {
            return Refuse(line, ImportRefusals.Duplicate());
        }

        if (!request.Commit)
        {
            return (line, null);
        }

        var saved = await importer.SaveAsync(draft, details, cancellationToken);
        return saved.IsSuccess
            ? (line with { DocumentId = saved.Value.Id, RegistrationNumber = saved.Value.RegistrationNumber }, null)
            : Refuse(line, saved.Error);
    }
}
