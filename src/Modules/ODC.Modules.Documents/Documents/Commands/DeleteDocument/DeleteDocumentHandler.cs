using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.DeleteDocument;

/// <summary>
/// Deletes the document with its annexes and, after the save, their files.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="packages">Records the deletion of every document.</param>
/// <param name="domainEvents">Tells that the document is gone.</param>
internal sealed class DeleteDocumentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IFileStorage fileStorage, DocumentPackages packages, DomainEvents domainEvents)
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

        var found = await desk.FindPackageAsync(
            db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures).Include(static d => d.SentVersion),
            id,
            cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        if (!await desk.MayManageAsync(package.Main, cancellationToken))
        {
            return Error.Forbidden();
        }

        // Only a document nobody ever signed is deleted (EnsureCanBeDeleted), so its own file and the one its signers were
        // sent, while it was being corrected, are all there is.
        var stored = package.Documents
            .SelectMany(static d => new[] { d.File.StorageKey, d.SentVersion?.File.StorageKey })
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var resolutions = await db.Resolutions.AsNoTracking().Where(r => r.DocumentId == id).Select(static r => r.Id).ToListAsync(cancellationToken);
        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            package.EnsureCanBeDeleted();

            // The resolutions go with the document, and the notifications about them too.
            resolutions.ForEach(resolution => domainEvents.Raise(new ItemDeleted(resolution)));
            foreach (var document in package.Documents.Reverse())
            {
                db.Documents.Remove(document);
                domainEvents.Raise(new ItemDeleted(document.Id));
                packages.Record(AuditActions.DocumentDeleted, package, document, $"{document.RegistrationNumber} «{document.Title}»");
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsSuccess)
        {
            foreach (var storageKey in stored)
            {
                await fileStorage.DeleteAsync(storageKey, CancellationToken.None);
            }
        }

        return result;
    }
}
