using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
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
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;

/// <summary>
/// Saves the change of an annex and deletes a file nothing refers to any more, only after the database agreed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="annexes">The rules of annexes.</param>
/// <param name="types">The types of documents.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="packages">Records the change.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class UpdateAnnexHandler(
    OrganizationDbContext db,
    DocumentAnnexes annexes,
    DocumentTypeService types,
    DocumentFiles files,
    UploadScan scan,
    IFileStorage fileStorage,
    DocumentPackages packages,
    TimeProvider timeProvider) : IRequestHandler<UpdateAnnexCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateAnnexCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await annexes.FindToChangeAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        if (package.Annexes.FirstOrDefault(a => a.Id == request.AnnexId) is not { } annex)
        {
            return DocumentAnnexes.NotFound();
        }

        if (annex.Revision != request.Revision)
        {
            return Error.Concurrency();
        }

        if (request.File is not null && await annexes.CheckReceivedAsync(package.Main, annex, cancellationToken) is { } received)
        {
            return received;
        }

        // The type the annex has stays allowed even if it is offered no more.
        var type = await types.FindForDocumentAsync(request.DocumentTypeId, annex.DocumentTypeId, cancellationToken);
        if (!type.IsSuccess)
        {
            return type.Error;
        }

        if (request.File is not { } upload)
        {
            return await SaveAsync(package, annex, request, type.Value, newFile: null, cancellationToken);
        }

        var contentType = await DocumentAnnexes.CheckFileAsync(upload, cancellationToken);
        if (!contentType.IsSuccess)
        {
            return contentType.Error;
        }

        // The space of a new file is held until the annex is saved (audit RATE-01).
        var reserved = await files.ReserveAsync(annex.AuthorId, upload, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(upload, "document", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        var blob = await fileStorage.SaveAsync(upload.Content, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        try
        {
            var newFile = new StoredFile(upload.FileName, contentType.Value, blob.Size, blob.Sha256, blob.StorageKey);
            var result = await SaveAsync(package, annex, request, type.Value, newFile, cancellationToken);
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            // A refused save, and one an exception ended too, leaves no file behind (audit OBJ-10).
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Changes the annex and saves it.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="annex">The annex.</param>
    /// <param name="request">The change.</param>
    /// <param name="type">The type.</param>
    /// <param name="newFile">The new file, already stored, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SaveAsync(DocumentPackage package, Document annex, UpdateAnnexCommand request, DocumentType type, StoredFile? newFile, CancellationToken cancellationToken)
    {
        var previous = annex.File;
        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            var now = timeProvider.GetUtcNow();
            var signatures = annex.Signatures.Count;
            annex.Revise();
            annex.UpdateDetails(request.Title, request.Description, type.Id, package.Main.OrganizationUnitId);
            annex.FillIn(DocumentFields.Read(type.Fields, request.Fields), [.. annex.Tags.Select(static t => t.Tag)]);
            if (newFile is not null)
            {
                // Signatures that stop counting are kept as annulled with the file they were made on.
                annex.Annul(annex.ReplaceFile(newFile, annex.AuthorId, now), previous, AnnulmentReason.FileReplaced, now);
            }

            // Another kind of file may need another format of the signature.
            annex.Follow(package.Main, now);
            package.Main.Touch(now);

            var details = $"{annex.NumberInTrail} «{annex.Title}»";
            if (newFile is not null)
            {
                details += $": новий файл {newFile.FileName}";
            }

            var removed = signatures - annex.Signatures.Count;
            if (removed > 0)
            {
                details += $", анульовано підписів: {removed}";
            }

            packages.Record(AuditActions.DocumentAnnexChanged, package, annex, details);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsSuccess && newFile is not null)
        {
            await files.DeleteUnusedAsync(annex, [previous.StorageKey]);
        }

        return result;
    }
}
