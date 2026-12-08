using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;

/// <summary>
/// Deletes the signed file of its owner (anyone else gets 404), audits it and removes its files after the save.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DeleteSignedFileHandler(OrganizationDbContext db, ICurrentUser currentUser, IFileStorage fileStorage, IAuditLogger audit)
    : IRequestHandler<DeleteSignedFileCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteSignedFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var file = await db.SignedFiles.Include(static f => f.Originals).FirstOrDefaultAsync(f => f.Id == request.Id && f.OwnerId == me, cancellationToken);
        if (file is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        var keys = file.StorageKeys().ToList();
        db.SignedFiles.Remove(file);
        audit.Add(AuditActions.SignedFileDeleted, nameof(SignedFile), file.Id.ToString(), $"Файлів: {file.FileCount}; {file.Format}");
        await db.SaveChangesAsync(cancellationToken);
        foreach (var key in keys)
        {
            await fileStorage.DeleteAsync(key, CancellationToken.None);
        }

        return Result.Success();
    }
}
