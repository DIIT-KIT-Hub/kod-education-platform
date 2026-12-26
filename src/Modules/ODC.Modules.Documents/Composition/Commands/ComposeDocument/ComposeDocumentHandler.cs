using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Commands.ComposeDocument;

/// <summary>
/// Makes the file outside any transaction, stores it like an uploaded one and puts it in place of the former. A document
/// changed meanwhile keeps what it has: the save fails on its version.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="annexes">Finds a document its author may change now.</param>
/// <param name="composer">Makes the file.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="packages">Records the change.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ComposeDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentAnnexes annexes,
    DocumentComposer composer,
    DocumentFiles files,
    IFileStorage storage,
    UploadScan scan,
    DocumentPackages packages,
    TimeProvider timeProvider) : IRequestHandler<ComposeDocumentCommand, Result<DocumentFileInfoDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentFileInfoDto>> HandleAsync(ComposeDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await annexes.FindToChangeAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        var document = package.Main;
        if (!document.IsComposed)
        {
            return Error.Validation(Texts.T("Файл цього документа завантажив автор, тому формувати його не потрібно."));
        }

        var composed = await composer.ComposeAsync(document, cancellationToken);
        if (!composed.IsSuccess)
        {
            return composed.Error;
        }

        if (composed.Value.Content is not { } content)
        {
            return await KeepFileAsync(package, composed.Value.Digest, cancellationToken);
        }

        var name = DocumentComposer.FileNameOf(document.Title, composed.Value.Extension);
        await using var stream = new MemoryStream(content, writable: false);
        var upload = new FileUpload(stream, name, DocumentFileRules.DocumentTypes[composed.Value.Extension], content.Length);
        var reserved = await files.ReserveAsync(me, upload, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(upload, "document", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        var blob = await storage.SaveAsync(stream, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var previousFile = document.File;
        string[] previousKeys = document.SentVersion is { } sentVersion ? [previousFile.StorageKey, sentVersion.File.StorageKey] : [previousFile.StorageKey];
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync(async () =>
            {
                // Another file is another document to send: a card that showed the former one no longer sends it.
                document.Revise();
                var now = timeProvider.GetUtcNow();
                var removed = document.ReplaceFile(new StoredFile(name, upload.ContentType, blob.Size, blob.Sha256, blob.StorageKey), me, now);
                document.Annul(removed, previousFile, AnnulmentReason.FileReplaced, now);

                // A .docx cannot carry PAdES: the signature moves to the format such a file has.
                _ = document.ChooseSignature(null, null, null);
                document.AcceptComposition(composed.Value.Digest);
                package.FollowMain(now);
                var details = $"{document.NumberInTrail} «{document.Title}»: {name}";
                packages.Record(AuditActions.DocumentComposed, package, document, removed.Count > 0 ? $"{details}, анульовано підписів: {removed.Count}" : details);
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            });
            saved = result.IsSuccess;
            if (!result.IsSuccess)
            {
                return result.Error;
            }

            await files.DeleteUnusedAsync(document, previousKeys);
            return InfoOf(document.File);
        }
        finally
        {
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// What the client is told of a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>Its metadata.</returns>
    private static DocumentFileInfoDto InfoOf(StoredFile file) => new(file.FileName, file.ContentType, file.Size, file.Sha256, file.IsPdf);

    /// <summary>
    /// Keeps the file, whose content would be the same, with its signatures.
    /// </summary>
    /// <param name="package">The document with its annexes.</param>
    /// <param name="digest">The digest of the content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private async Task<Result<DocumentFileInfoDto>> KeepFileAsync(DocumentPackage package, string digest, CancellationToken cancellationToken)
    {
        var document = package.Main;
        if (document.AwaitsFile)
        {
            var result = await DomainErrors.RunGuardedAsync(async () =>
            {
                document.AcceptComposition(digest);
                packages.Record(AuditActions.DocumentComposed, package, document, $"{document.NumberInTrail} «{document.Title}»: файл без змін");
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            });
            if (!result.IsSuccess)
            {
                return result.Error;
            }
        }

        return InfoOf(document.File);
    }
}
