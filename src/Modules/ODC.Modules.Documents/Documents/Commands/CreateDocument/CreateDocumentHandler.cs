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
/// Validates the file, the unit and the route, stores the file and saves the document. A stored file is deleted
/// again when the document could not be saved.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="submissions">How often documents may be sent.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="numbers">The registration number generator.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    SubmissionLimits submissions,
    DocumentFiles files,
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

        var contentType = DocumentFileRules.ResolveDocumentType(command.File.FileName);
        if (contentType is null)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (command.File.Length > DocumentFileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", DocumentFileRules.MaxDocumentSize / 1024 / 1024));
        }

        if (!await FileSignatures.MatchesAsync(command.File.Content, command.File.FileName, cancellationToken))
        {
            return FileSignatures.Mismatch(command.File.FileName);
        }

        var allowedUnits = await desk.GetAuthorUnitsAsync(cancellationToken);
        if (!allowedUnits.Any(u => u.Id == command.OrganizationUnitId))
        {
            return Error.Validation(Texts.T("Оберіть підрозділ, до якого Ви належите."));
        }

        var route = command.Stages.SelectMany(static s => s.Participants).ToList();
        if (await desk.CheckParticipantsAsync(route, cancellationToken) is { } invalidRoute)
        {
            return invalidRoute;
        }

        // A new document sent at once asks its participants like one sent again (review R4-C04).
        if (command.Submit && route.Count > 0 && submissions.Count(me, document: null, route.Select(static p => p.UserId)) is { IsSuccess: false } tooOften)
        {
            return tooOften.Error;
        }

        // The space of the file is held until the document is saved (audit RATE-01).
        var reserved = await files.ReserveAsync(me, command.File, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        var blob = await fileStorage.SaveAsync(command.File.Content, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var number = await numbers.GetNextAsync(cancellationToken);
                var file = new StoredFile(command.File.FileName, contentType, blob.Size, blob.Sha256, blob.StorageKey);
                var document = new Document(number, command.Title, command.Description, command.Kind, me, command.OrganizationUnitId, file);
                document.SetRoute(command.Stages, timeProvider.GetUtcNow());
                var format = command.Signature.Format ?? SignatureChain.DefaultFormat(file.IsPdf);
                document.SetSignatureProfile(
                    format,
                    command.Signature.Packaging ?? SignatureChain.DefaultPackaging,
                    command.Signature.Level ?? SignatureChain.DefaultLevelOf(format));
                if (command.Submit)
                {
                    document.Submit(timeProvider.GetUtcNow());
                }

                await desk.AdmitSignersAsync(document, cancellationToken);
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
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }
}
