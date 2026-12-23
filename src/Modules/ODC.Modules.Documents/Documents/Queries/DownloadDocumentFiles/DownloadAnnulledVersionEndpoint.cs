using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// <c>GET /api/v1/documents/{id}/annulled-signatures/{signatureId}/document</c>.
/// </summary>
internal sealed class DownloadAnnulledVersionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/annulled-signatures/{signatureId:guid}/document", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the version of the document an annulled signature was made on.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The annulled signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document version.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetAnnulledSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAnnulledSignatureFileQuery(id, signatureId, SignedVersion: true), cancellationToken)).ToFile();
}
