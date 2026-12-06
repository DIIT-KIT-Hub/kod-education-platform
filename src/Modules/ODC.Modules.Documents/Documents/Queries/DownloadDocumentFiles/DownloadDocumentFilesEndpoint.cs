using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// <c>GET /api/v1/documents/{id}/file</c>, <c>GET /api/v1/documents/{id}/signatures/{signatureId}/file</c> and the
/// files of annulled signatures (<c>…/annulled-signatures/{signatureId}/file</c> and <c>…/document</c>).
/// </summary>
internal sealed class DownloadDocumentFilesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var documents = DocumentService.MapDocuments(api);
        documents.MapGet("{id:guid}/file", DownloadFileAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        documents.MapGet("{id:guid}/signatures/{signatureId:guid}/file", DownloadSignatureAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        documents.MapGet("{id:guid}/annulled-signatures/{signatureId:guid}/file", DownloadAnnulledSignatureAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        documents.MapGet("{id:guid}/annulled-signatures/{signatureId:guid}/document", DownloadAnnulledVersionAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
    }

    /// <summary>
    /// Downloads the file of an annulled signature.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The annulled signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAnnulledSignatureAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetAnnulledSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAnnulledSignatureFileQuery(id, signatureId, SignedVersion: false), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads the version of the document an annulled signature was made on.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The annulled signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document version.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAnnulledVersionAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetAnnulledSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAnnulledSignatureFileQuery(id, signatureId, SignedVersion: true), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads the document file (the browser signs exactly these bytes).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadFileAsync(Guid id, IRequestHandler<GetDocumentFileQuery, Result<DownloadableFile>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentFileQuery(id), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads a signature file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadSignatureAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignatureFileQuery(id, signatureId), cancellationToken)).ToFile();
}
