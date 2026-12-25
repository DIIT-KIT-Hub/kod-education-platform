using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;

/// <summary>
/// <c>GET /api/v1/external-signing/document/file</c> and <c>/signed-file</c>.
/// </summary>
internal sealed class DownloadExternalFileEndpoint : IEndpoint
{
    /// <summary>
    /// The header with the SHA-256 the cabinet registered.
    /// </summary>
    public const string HashHeader = "X-Content-Sha256";

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("file", DocumentAsync).Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet).WithLongAnswer();
        group.MapGet("signed-file", SignedAsync).Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet).WithLongAnswer();
    }

    /// <summary>
    /// Downloads the file to sign.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static Task<Results<FileStreamHttpResult, ProblemHttpResult>> DocumentAsync(
        IRequestHandler<DownloadExternalFileQuery, Result<ExternalFileDto>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
        => AnswerAsync(ExternalFileKind.Document, handler, response, cancellationToken);

    /// <summary>
    /// Downloads the signed file.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static Task<Results<FileStreamHttpResult, ProblemHttpResult>> SignedAsync(
        IRequestHandler<DownloadExternalFileQuery, Result<ExternalFileDto>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
        => AnswerAsync(ExternalFileKind.Signed, handler, response, cancellationToken);

    /// <summary>
    /// Answers with a file.
    /// </summary>
    /// <param name="kind">Which file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the refusal.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> AnswerAsync(
        ExternalFileKind kind,
        IRequestHandler<DownloadExternalFileQuery, Result<ExternalFileDto>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new DownloadExternalFileQuery(kind), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        response.Headers[HashHeader] = result.Value.Sha256;
        Result<DownloadableFile> file = result.Value.File;
        return file.ToFile();
    }
}
