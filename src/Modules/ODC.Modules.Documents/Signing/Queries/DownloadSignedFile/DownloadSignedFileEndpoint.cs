using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;

/// <summary>
/// <c>GET /api/v1/signing/files/{id}/signature</c> and <c>GET /api/v1/signing/files/{id}/originals/{originalId}</c>.
/// </summary>
internal sealed class DownloadSignedFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("signing/files/{id:guid}/signature", DownloadSignatureAsync).WithTags("Signing").RequirePermission(Permissions.Signing.Use).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        api.MapGet("signing/files/{id:guid}/originals/{originalId:guid}", DownloadOriginalAsync).WithTags("Signing").RequirePermission(Permissions.Signing.Use).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
    }

    /// <summary>
    /// Downloads the signature file.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadSignatureAsync(
        Guid id,
        IRequestHandler<GetSignedFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileQuery(id, null), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads a signed file kept beside a detached signature.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="originalId">The kept file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadOriginalAsync(
        Guid id,
        Guid originalId,
        IRequestHandler<GetSignedFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileQuery(id, originalId), cancellationToken)).ToFile();
}
