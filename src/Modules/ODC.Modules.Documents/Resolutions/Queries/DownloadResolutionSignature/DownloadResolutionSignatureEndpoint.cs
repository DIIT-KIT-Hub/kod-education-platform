using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.DownloadResolutionSignature;

/// <summary>
/// <c>GET /api/v1/resolutions/{id}/signatures/{signatureId}/file</c>.
/// </summary>
internal sealed class DownloadResolutionSignatureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/signatures/{signatureId:guid}/file", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the signed statement of a resolution (<c>.p7s</c>, the statement inside it).
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<DownloadResolutionSignatureQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadResolutionSignatureQuery(id, signatureId), cancellationToken)).ToFile();
}
