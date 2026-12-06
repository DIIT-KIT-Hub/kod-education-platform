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
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.DeleteDocument;

/// <summary>
/// Deletes the document and, after the save, its file.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DeleteDocumentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IFileStorage fileStorage, IAuditLogger audit)
    : IRequestHandler<DeleteDocumentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents
            .Include(static d => d.Signers)
            .Include(static d => d.Signatures)
            .Include(static d => d.AnnulledSignatures)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (document.AuthorId != me && !currentUser.Has(Permissions.Documents.Manage))
        {
            return Error.Forbidden();
        }

        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            document.EnsureCanBeDeleted();
            db.Documents.Remove(document);
            audit.Add(AuditActions.DocumentDeleted, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber} «{document.Title}»");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsSuccess)
        {
            // The annulled signatures go with the document (its deletion is audited), and so do their files.
            var keys = document.AnnulledSignatures
                .SelectMany(static s => new[] { s.File.StorageKey, s.SignedFile.StorageKey })
                .Prepend(document.File.StorageKey)
                .Distinct(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                await fileStorage.DeleteAsync(key, CancellationToken.None);
            }
        }

        return result;
    }
}
