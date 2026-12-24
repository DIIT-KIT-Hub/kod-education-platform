using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationQrCode;

/// <summary>
/// <c>GET /api/v1/documents/{id}/verification-code/qr</c>.
/// </summary>
internal sealed class GetVerificationQrCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("{id:guid}/verification-code/qr", HandleAsync);

    /// <summary>
    /// Returns the QR code as a PNG image no browser keeps: a revoked code must not be printed from a cache.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image, or 404 when the document has no code.</returns>
    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetVerificationQrCodeQuery, Result<byte[]>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var image = await handler.HandleAsync(new GetVerificationQrCodeQuery(id), cancellationToken);
        if (!image.IsSuccess)
        {
            return image.Error.ToProblem();
        }

        response.Headers.CacheControl = "private, no-store";
        return TypedResults.Bytes(image.Value, MediaTypeNames.Image.Png);
    }
}
