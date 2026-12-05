using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Domain;
using ODC.Modules.Documents.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents;

/// <summary>
/// The files of a visible document: the document itself (the browser signs exactly these bytes) and its signatures.
/// </summary>
public static class DownloadDocumentFiles
{
    /// <summary>
    /// The document file.
    /// </summary>
    /// <param name="Id">The document.</param>
    [RequirePermission(Permissions.Documents.View)]
    public sealed record FileQuery(Guid Id) : IQuery<Result<DownloadableFile>>;

    /// <summary>
    /// A signature file, named after the document at download time (signatures stored under older names download the
    /// same way).
    /// </summary>
    /// <param name="Id">The document.</param>
    /// <param name="SignatureId">The signature.</param>
    [RequirePermission(Permissions.Documents.View)]
    public sealed record SignatureQuery(Guid Id, Guid SignatureId) : IQuery<Result<DownloadableFile>>;

    /// <summary>
    /// A file kept with an annulled signature: the signature itself or the version of the document it was made on.
    /// </summary>
    /// <param name="Id">The document.</param>
    /// <param name="SignatureId">The annulled signature.</param>
    /// <param name="SignedVersion">Whether to open the document version instead of the signature.</param>
    [RequirePermission(Permissions.Documents.View)]
    public sealed record AnnulledQuery(Guid Id, Guid SignatureId, bool SignedVersion) : IQuery<Result<DownloadableFile>>;

    /// <summary>
    /// Opens the document file.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="desk">The shared document rules.</param>
    /// <param name="fileStorage">The private file storage.</param>
    internal sealed class FileHandler(OrganizationDbContext db, DocumentDesk desk, IFileStorage fileStorage) : IRequestHandler<FileQuery, Result<DownloadableFile>>
    {
        /// <inheritdoc />
        public async Task<Result<DownloadableFile>> HandleAsync(FileQuery request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (!await desk.IsVisibleAsync(request.Id, cancellationToken))
            {
                return DocumentDesk.NotFound();
            }

            var file = await db.Documents.AsNoTracking().Where(d => d.Id == request.Id).Select(static d => d.File).FirstAsync(cancellationToken);
            var stream = await fileStorage.OpenReadAsync(file.StorageKey, cancellationToken);
            return new DownloadableFile(stream, file.FileName, file.ContentType);
        }
    }

    /// <summary>
    /// Opens a signature file.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="desk">The shared document rules.</param>
    /// <param name="fileStorage">The private file storage.</param>
    internal sealed class SignatureHandler(OrganizationDbContext db, DocumentDesk desk, IFileStorage fileStorage) : IRequestHandler<SignatureQuery, Result<DownloadableFile>>
    {
        /// <inheritdoc />
        public async Task<Result<DownloadableFile>> HandleAsync(SignatureQuery request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var (id, signatureId) = (request.Id, request.SignatureId);
            if (!await desk.IsVisibleAsync(id, cancellationToken))
            {
                return DocumentDesk.NotFound();
            }

            var signature = await db.DocumentSignatures
                .AsNoTracking()
                .Where(s => s.Id == signatureId && s.DocumentId == id)
                .Select(static s => new { s.File, s.Format })
                .FirstOrDefaultAsync(cancellationToken);
            if (signature is null)
            {
                return Error.NotFound(Texts.T("Підпис не знайдено."));
            }

            var documentName = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(static d => d.File.FileName).FirstAsync(cancellationToken);
            var stream = await fileStorage.OpenReadAsync(signature.File.StorageKey, cancellationToken);
            return new DownloadableFile(stream, SignedFileName.For(documentName, signature.Format), signature.File.ContentType);
        }
    }

    /// <summary>
    /// Opens a file kept with an annulled signature.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="desk">The shared document rules.</param>
    /// <param name="fileStorage">The private file storage.</param>
    internal sealed class AnnulledHandler(OrganizationDbContext db, DocumentDesk desk, IFileStorage fileStorage) : IRequestHandler<AnnulledQuery, Result<DownloadableFile>>
    {
        /// <inheritdoc />
        public async Task<Result<DownloadableFile>> HandleAsync(AnnulledQuery request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (!await desk.IsVisibleAsync(request.Id, cancellationToken))
            {
                return DocumentDesk.NotFound();
            }

            var signature = await db.AnnulledSignatures
                .AsNoTracking()
                .Where(s => s.Id == request.SignatureId && s.DocumentId == request.Id)
                .Select(static s => new { s.File, s.SignedFile, s.Format })
                .FirstOrDefaultAsync(cancellationToken);
            if (signature is null)
            {
                return Error.NotFound(Texts.T("Підпис не знайдено."));
            }

            if (request.SignedVersion)
            {
                var version = await fileStorage.OpenReadAsync(signature.SignedFile.StorageKey, cancellationToken);
                return new DownloadableFile(version, signature.SignedFile.FileName, signature.SignedFile.ContentType);
            }

            var stream = await fileStorage.OpenReadAsync(signature.File.StorageKey, cancellationToken);
            return new DownloadableFile(stream, SignedFileName.For(signature.SignedFile.FileName, signature.Format), signature.File.ContentType);
        }
    }

    /// <summary>
    /// <c>GET /api/v1/documents/{id}/file</c>, <c>GET /api/v1/documents/{id}/signatures/{signatureId}/file</c> and the
    /// files of annulled signatures (<c>…/annulled-signatures/{signatureId}/file</c> and <c>…/document</c>).
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api)
        {
            var documents = DocumentDesk.MapDocuments(api);
            documents.MapGet("{id:guid}/file", FileAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
            documents.MapGet("{id:guid}/signatures/{signatureId:guid}/file", SignatureAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
            documents.MapGet("{id:guid}/annulled-signatures/{signatureId:guid}/file", AnnulledSignatureAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
            documents.MapGet("{id:guid}/annulled-signatures/{signatureId:guid}/document", AnnulledVersionAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        }

        /// <summary>
        /// Downloads the file of an annulled signature.
        /// </summary>
        /// <param name="id">The document.</param>
        /// <param name="signatureId">The annulled signature.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The signature file.</returns>
        private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> AnnulledSignatureAsync(
            Guid id,
            Guid signatureId,
            IRequestHandler<AnnulledQuery, Result<DownloadableFile>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new AnnulledQuery(id, signatureId, SignedVersion: false), cancellationToken)).ToFile();

        /// <summary>
        /// Downloads the version of the document an annulled signature was made on.
        /// </summary>
        /// <param name="id">The document.</param>
        /// <param name="signatureId">The annulled signature.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The document version.</returns>
        private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> AnnulledVersionAsync(
            Guid id,
            Guid signatureId,
            IRequestHandler<AnnulledQuery, Result<DownloadableFile>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new AnnulledQuery(id, signatureId, SignedVersion: true), cancellationToken)).ToFile();

        /// <summary>
        /// Downloads the document file (the browser signs exactly these bytes).
        /// </summary>
        /// <param name="id">The document.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The file.</returns>
        private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> FileAsync(Guid id, IRequestHandler<FileQuery, Result<DownloadableFile>> handler, CancellationToken cancellationToken)
            => (await handler.HandleAsync(new FileQuery(id), cancellationToken)).ToFile();

        /// <summary>
        /// Downloads a signature file.
        /// </summary>
        /// <param name="id">The document.</param>
        /// <param name="signatureId">The signature.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The signature file.</returns>
        private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> SignatureAsync(
            Guid id,
            Guid signatureId,
            IRequestHandler<SignatureQuery, Result<DownloadableFile>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new SignatureQuery(id, signatureId), cancellationToken)).ToFile();
    }
}
