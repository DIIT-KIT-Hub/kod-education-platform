using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.CreateDocument;

/// <summary>
/// Validates the file, the unit and the signers, stores the file and saves the document. A stored file is deleted
/// again when the document could not be saved.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="numbers">The registration number generator.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    IFileStorage fileStorage,
    IDocumentNumberGenerator numbers,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<CreateDocumentCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = request;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var contentType = FileRules.ResolveDocumentType(command.File.FileName);
        if (contentType is null)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (command.File.Length > FileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", FileRules.MaxDocumentSize / 1024 / 1024));
        }

        if (!await FileSignatures.MatchesAsync(command.File.Content, command.File.FileName, cancellationToken))
        {
            return Error.Validation(FileSignatures.Mismatch(command.File.FileName), "file_content_mismatch");
        }

        var allowedUnits = await desk.GetAuthorUnitsAsync(cancellationToken);
        if (!allowedUnits.Any(u => u.Id == command.OrganizationUnitId))
        {
            return Error.Validation(Texts.T("Оберіть підрозділ, до якого Ви належите."));
        }

        var signerIds = command.SignerIds.Distinct().ToList();
        if (await desk.CheckSignersAsync(signerIds, cancellationToken) is { } invalidSigners)
        {
            return invalidSigners;
        }

        var blob = await fileStorage.SaveAsync(command.File.Content, "documents", FileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        Guid? documentId = null;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var number = await numbers.GetNextAsync(cancellationToken);
                var file = new StoredFile(command.File.FileName, contentType, blob.Size, blob.Sha256, blob.StorageKey);
                var document = new Document(number, command.Title, command.Description, command.Kind, me, command.OrganizationUnitId, command.SigningMode, file);
                document.SetRoute(signerIds, command.SigningMode, timeProvider.GetUtcNow());
                var format = command.Signature.Format ?? SignatureChain.DefaultFormat(file.IsPdf);
                document.SetSignatureProfile(
                    format,
                    command.Signature.Packaging ?? SignatureChain.DefaultPackaging,
                    command.Signature.Level ?? SignatureChain.DefaultLevelOf(format));
                if (command.Submit)
                {
                    document.Submit(timeProvider.GetUtcNow());
                }

                await desk.AdmitSignersAsync(signerIds, cancellationToken);
                documentId = document.Id;
                db.Documents.Add(document);
                audit.Add(AuditActions.DocumentCreated, nameof(Document), document.Id.ToString(), $"{number} «{document.Title}»");
                await db.SaveChangesAsync(cancellationToken);
                return document.Id;
            });

            saved = result.IsSuccess;

            return result;
        }
        finally
        {
            // A failure after the commit (an interceptor of the save) leaves a document that needs its file.
            if (!saved && !await SavedAsync(documentId))
            {
                await fileStorage.DeleteAsync(blob.StorageKey, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Whether the document was saved after all (an unanswered check counts as saved: the file stays).
    /// </summary>
    /// <param name="id">The document (null: it was not being saved yet).</param>
    /// <returns>The result.</returns>
    private async Task<bool> SavedAsync(Guid? id)
    {
        if (id is null)
        {
            return false;
        }

        try
        {
            return await db.Documents.AsNoTracking().AnyAsync(d => d.Id == id, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return true;
        }
    }
}
