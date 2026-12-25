using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;

/// <summary>
/// Stores the file and registers the annex as a document of its own that follows the main one. Two annexes added at the
/// same moment collide on the main document, and the later one is told to try again.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="annexes">The rules of annexes.</param>
/// <param name="types">The types of documents.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddAnnexHandler(
    OrganizationDbContext db,
    DocumentAnnexes annexes,
    DocumentTypeService types,
    DocumentFiles files,
    UploadScan scan,
    IFileStorage fileStorage,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<AddAnnexCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(AddAnnexCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await annexes.FindToChangeAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var main = found.Value.Main;
        if (main.AnnexCount >= Document.MaxAnnexes)
        {
            return Error.Validation(Texts.T("Документ може мати не більше {0} додатків.", Document.MaxAnnexes));
        }

        var contentType = await DocumentAnnexes.CheckFileAsync(request.File, cancellationToken);
        if (!contentType.IsSuccess)
        {
            return contentType.Error;
        }

        var type = await types.FindForDocumentAsync(request.DocumentTypeId ?? main.DocumentTypeId, main.DocumentTypeId, cancellationToken);
        if (!type.IsSuccess)
        {
            return type.Error;
        }

        // A mistake in the fields is told before the file is stored.
        var sharesFields = type.Value.Id == main.DocumentTypeId && request.Fields is null or [];
        if (!sharesFields)
        {
            var filled = await DomainErrors.RunGuardedAsync(() =>
            {
                _ = DocumentFields.Read(type.Value.Fields, request.Fields ?? []);
                return Task.FromResult(Result.Success());
            });
            if (!filled.IsSuccess)
            {
                return filled.Error;
            }
        }

        // The space of the file is held until the annex is saved (audit RATE-01): it counts like any other document's.
        var reserved = await files.ReserveAsync(main.AuthorId, request.File, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(request.File, "document", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        var blob = await fileStorage.SaveAsync(request.File.Content, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var now = timeProvider.GetUtcNow();
                var order = main.AnnexCount + 1;
                var number = await annexes.GetNextNumberAsync(main, type.Value, cancellationToken);
                var file = new StoredFile(request.File.FileName, contentType.Value, blob.Size, blob.Sha256, blob.StorageKey);
                var annex = new Document(number, TitleOf(request.Title, order, main), request.Description, type.Value.Id, main.AuthorId, main.OrganizationUnitId, file);
                if (sharesFields)
                {
                    annex.CopyFields(main);
                }
                else
                {
                    annex.FillIn(DocumentFields.Read(type.Value.Fields, request.Fields ?? []), []);
                }

                annex.Join(main, order, now);
                main.CountAnnexes(order);
                main.Touch(now);
                db.Documents.Add(annex);
                audit.Add(AuditActions.DocumentAnnexAdded, nameof(Document), main.Id.ToString(), $"{main.RegistrationNumber}: {annex.RegistrationNumber} «{annex.Title}»");
                audit.Add(AuditActions.DocumentCreated, nameof(Document), annex.Id.ToString(), $"{annex.RegistrationNumber} «{annex.Title}» → {main.RegistrationNumber}");
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    return annex.Id;
                }
                catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
                {
                    return Error.Concurrency();
                }
            });

            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            // A failure after the commit (an interceptor of the save) leaves an annex that needs its file.
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// The title of an annex: the one given, else «Додаток N до …», cut to the longest title a document has.
    /// </summary>
    /// <param name="given">The title given, if any.</param>
    /// <param name="order">The place of the annex.</param>
    /// <param name="main">The main document.</param>
    /// <returns>The title.</returns>
    private static string TitleOf(string? given, int order, Document main)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            return given;
        }

        var title = Texts.T("Додаток {0} до «{1}»", order, main.Title);
        return title.Length <= Document.TitleMaxLength ? title : $"{title[..(Document.TitleMaxLength - 1)].TrimEnd()}…";
    }
}
