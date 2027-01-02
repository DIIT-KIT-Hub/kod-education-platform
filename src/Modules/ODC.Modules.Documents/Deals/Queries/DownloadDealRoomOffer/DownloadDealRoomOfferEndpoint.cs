using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.DownloadDealRoomOffer;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/offers/{offerId}/file</c>.
/// </summary>
internal sealed class DownloadDealRoomOfferEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/offers/{offerId:guid}/file", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads an offered file while it waits for a decision: the leads and the one who offered it.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="offerId">The offer.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid offerId,
        IRequestHandler<DownloadDealRoomOfferQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadDealRoomOfferQuery(id, offerId), cancellationToken)).ToFile();
}
