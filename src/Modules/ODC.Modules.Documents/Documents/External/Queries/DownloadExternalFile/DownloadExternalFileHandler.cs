using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;

/// <summary>
/// Handles <see cref="DownloadExternalFileQuery"/>.
/// </summary>
/// <param name="desk">Checks the invitation.</param>
/// <param name="fileStorage">The private files.</param>
internal sealed class DownloadExternalFileHandler(ExternalDesk desk, IFileStorage fileStorage) : IRequestHandler<DownloadExternalFileQuery, Result<ExternalFileDto>>
{
    /// <inheritdoc />
    public async Task<Result<ExternalFileDto>> HandleAsync(DownloadExternalFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: true, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var document = found.Value.Document;
        var file = request.Kind == ExternalFileKind.Document ? document.File : SignedFileOf(document, found.Value.Signer.Id);
        if (file is null)
        {
            return DocumentService.NotFound();
        }

        var stream = await fileStorage.OpenReadAsync(file.StorageKey, cancellationToken);
        return new ExternalFileDto(new DownloadableFile(stream, file.FileName, file.ContentType), file.Sha256);
    }

    /// <summary>
    /// The signed file: where every signature is added to the newest version, that version (the person signs it, too); an
    /// independent signature only when it is their own.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="invitedSignerId">The person's place on the route.</param>
    /// <returns>The file, or <see langword="null"/> without one.</returns>
    private static StoredFile? SignedFileOf(Document document, Guid invitedSignerId)
        => SignatureChain.IsCumulative(document.SignatureFormat)
            ? document.LatestSignature?.File
            : document.Signatures.FirstOrDefault(s => s.InvitedSignerId == invitedSignerId)?.File;
}
