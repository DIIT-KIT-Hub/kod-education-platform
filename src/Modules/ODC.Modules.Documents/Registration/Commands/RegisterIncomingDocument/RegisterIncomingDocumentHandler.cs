using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Services;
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

namespace ODC.Modules.Documents.Registration.Commands.RegisterIncomingDocument;

/// <summary>
/// Checks the file and what the registrar wrote, stores the file and saves the document with its line in the journal in one
/// transaction. A stored file is deleted again when the document could not be saved. The registrar is the author: they may
/// put a route on the document later, like on any draft.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Whose documents the user registers, the journal and the correspondent.</param>
/// <param name="registrar">Gives the index.</param>
/// <param name="types">The types of documents.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RegisterIncomingDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    RegistrationDesk desk,
    JournalRegistrar registrar,
    DocumentTypeService types,
    DocumentFiles files,
    IFileStorage fileStorage,
    UploadScan scan,
    IAuditLogger audit) : IRequestHandler<RegisterIncomingDocumentCommand, Result<Guid>>
{
    /// <summary>
    /// How many times a document is registered again when another one took its index meanwhile.
    /// </summary>
    private const int RegistrationAttempts = 3;

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(RegisterIncomingDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var contentType = DocumentFileRules.ResolveDocumentType(request.File.FileName);
        if (contentType is null)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (request.File.Length > DocumentFileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", DocumentFileRules.MaxDocumentSize / 1024 / 1024));
        }

        if (!await FileSignatures.MatchesAsync(request.File.Content, request.File.FileName, cancellationToken))
        {
            return FileSignatures.Mismatch(request.File.FileName);
        }

        var scope = await desk.GetScopeAsync(cancellationToken);
        if (!scope.Contains(request.OrganizationUnitId) || !await db.OrganizationUnits.AnyAsync(u => u.Id == request.OrganizationUnitId && u.IsActive, cancellationToken))
        {
            return Error.Validation(Texts.T("Оберіть підрозділ, документи якого Ви реєструєте."));
        }

        var journal = await desk.FindJournalAsync(request.JournalId, request.OrganizationUnitId, isIncoming: true, cancellationToken);
        if (!journal.IsSuccess)
        {
            return journal.Error;
        }

        var type = await types.FindForDocumentAsync(request.TypeId, current: null, cancellationToken);
        if (!type.IsSuccess)
        {
            return type.Error;
        }

        var completed = await desk.CompleteAsync(request.Facts, current: null, cancellationToken);
        if (!completed.IsSuccess)
        {
            return completed.Error;
        }

        var facts = completed.Value;
        if (await desk.FindDuplicateAsync(facts, except: null, cancellationToken) is { } duplicate)
        {
            return RegistrationDesk.Duplicate(duplicate);
        }

        // A mistake in the fields or the tags is told before the file is stored.
        var filled = await DomainErrors.RunGuardedAsync(() =>
        {
            _ = DocumentFields.Read(type.Value.Fields, request.Fields);
            _ = DocumentTag.Read(request.Tags ?? []);
            return Task.FromResult(Result.Success());
        });
        if (!filled.IsSuccess)
        {
            return filled.Error;
        }

        // The space of the file is held until the document is saved (audit RATE-01).
        var reserved = await files.ReserveAsync(me, request.File, cancellationToken);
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
            var result = await DomainErrors.RunGuardedAsync(() =>
            {
                var file = new StoredFile(request.File.FileName, contentType, blob.Size, blob.Sha256, blob.StorageKey);
                return RegisterAsync(() => Build(request, facts, me, file, type.Value), journal.Value, facts, me, cancellationToken);
            });
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            // A failure after the commit leaves a document that needs its file.
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Builds the document of the request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="facts">The completed facts.</param>
    /// <param name="author">The registrar.</param>
    /// <param name="file">The stored file.</param>
    /// <param name="type">The type.</param>
    /// <returns>The document without a number.</returns>
    private static Document Build(RegisterIncomingDocumentCommand request, RegistrationFacts facts, Guid author, StoredFile file, DocumentType type)
    {
        var document = new Document(null, request.Title, null, type.Id, author, request.OrganizationUnitId, file);
        document.MarkIncoming();
        document.FillIn(DocumentFields.Read(type.Fields, request.Fields), request.Tags ?? []);
        document.SetCounterparties(facts.CorrespondentId is { } correspondent ? [correspondent] : []);
        var format = SignatureChain.DefaultFormat(file.IsPdf, international: false);
        document.SetSignatureProfile(format, SignatureChain.DefaultPackaging, SignatureChain.DefaultLevelOf(format), international: false);
        return document;
    }

    /// <summary>
    /// Saves the document with its line; again when another document took the index meanwhile. A registration of the same
    /// document of the correspondent that was a moment faster refuses this one.
    /// </summary>
    /// <param name="build">Builds the document.</param>
    /// <param name="journal">The journal.</param>
    /// <param name="facts">The completed facts.</param>
    /// <param name="registrarId">The registrar.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the document, or the refusal.</returns>
    private async Task<Result<Guid>> RegisterAsync(Func<Document> build, RegistrationJournal journal, RegistrationFacts facts, Guid registrarId, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var again = false;
            try
            {
                return await ModelRules.InTransactionAsync(
                    db,
                    async ct =>
                    {
                        // The connection failed and the strategy runs the body again: nothing of the time before counts.
                        if (again)
                        {
                            Forget();
                        }

                        again = true;
                        var document = build();
                        db.Documents.Add(document);
                        _ = await registrar.RegisterAsync(new DocumentPackage(document, []), journal, facts, registrarId, ct);
                        audit.Add(AuditActions.DocumentCreated, nameof(Document), document.Id.ToString(), $"{document.NumberInTrail} «{document.Title}»");
                        await db.SaveChangesAsync(ct);
                        return document.Id;
                    },
                    (id, ct) => db.Documents.AnyAsync(d => d.Id == id, ct),
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (attempt < RegistrationAttempts && DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
            {
                Forget();
            }
            catch (DbUpdateException exception) when (RegistrationDesk.IsDuplicate(exception))
            {
                Forget();
                if (await desk.FindDuplicateAsync(facts, except: null, cancellationToken) is { } faster)
                {
                    return RegistrationDesk.Duplicate(faster);
                }

                throw;
            }
        }
    }

    /// <summary>
    /// Forgets a registration that failed: the document and its audit entries are made anew.
    /// </summary>
    private void Forget()
    {
        db.DiscardChanges();
        audit.Discard();
    }
}
