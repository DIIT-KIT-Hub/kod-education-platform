using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;

/// <summary>
/// <c>GET /api/v1/signing/files/{id}/originals/{originalId}</c>.
/// </summary>
internal sealed class DownloadSignedFileOriginalEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("files/{id:guid}/originals/{originalId:guid}", HandleAsync)
            .RequirePermission(Permissions.Signing.Use)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads a signed file kept beside a detached signature.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="originalId">The kept file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid originalId,
        IRequestHandler<GetSignedFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileQuery(id, originalId), cancellationToken)).ToFile();
}
