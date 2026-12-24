using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.DeleteDocument;

/// <summary>
/// Deletes the document and, after the save, its files.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="domainEvents">Tells that the document is gone.</param>
internal sealed class DeleteDocumentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IFileStorage fileStorage, IAuditLogger audit, DomainEvents domainEvents)
    : IRequestHandler<DeleteDocumentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (currentUser.Id is null)
        {
            return Error.Unauthorized();
        }

        var document = await db.FirstOrDefaultSplitAsync(
            db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures).Include(static d => d.SentVersion),
            d => d.Id == id,
            cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (!await desk.MayManageAsync(document, cancellationToken))
        {
            return Error.Forbidden();
        }

        var sentFile = document.SentVersion?.File.StorageKey;
        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            document.EnsureCanBeDeleted();
            db.Documents.Remove(document);
            domainEvents.Raise(new ItemDeleted(id));
            audit.Add(AuditActions.DocumentDeleted, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber} «{document.Title}»");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsSuccess)
        {
            // Only a document nobody ever signed is deleted (EnsureCanBeDeleted), so its own file and the one its signers
            // were sent, while it was being corrected, are all there is.
            await fileStorage.DeleteAsync(document.File.StorageKey, CancellationToken.None);
            if (sentFile is not null && sentFile != document.File.StorageKey)
            {
                await fileStorage.DeleteAsync(sentFile, CancellationToken.None);
            }
        }

        return result;
    }
}
