using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.DownloadLongTermCopy;

/// <summary>
/// <c>GET /api/v1/documents/{id}/signatures/{signatureId}/long-term-copy</c>.
/// </summary>
internal sealed class DownloadLongTermCopyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/signatures/{signatureId:guid}/long-term-copy", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the long-term copy of a signature file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetLongTermCopyFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetLongTermCopyFileQuery(id, signatureId), cancellationToken)).ToFile();
}
