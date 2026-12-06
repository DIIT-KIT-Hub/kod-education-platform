using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;

/// <summary>
/// Opens a file of a signed file for its owner only (anyone else gets 404).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="fileStorage">The private file storage.</param>
internal sealed class GetSignedFileHandler(OrganizationDbContext db, ICurrentUser currentUser, IFileStorage fileStorage)
    : IRequestHandler<GetSignedFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetSignedFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var signed = db.SignedFiles.AsNoTracking().Where(f => f.Id == request.Id && f.OwnerId == me);
        StoredFile? file;
        if (request.OriginalId is { } originalId)
        {
            file = await signed.SelectMany(static f => f.Originals).Where(o => o.Id == originalId).Select(static o => o.File).FirstOrDefaultAsync(cancellationToken);
        }
        else
        {
            file = await signed.Select(static f => f.Signature).FirstOrDefaultAsync(cancellationToken);
        }

        if (file is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        var stream = await fileStorage.OpenReadAsync(file.StorageKey, cancellationToken);
        return new DownloadableFile(stream, file.FileName, file.ContentType);
    }
}
