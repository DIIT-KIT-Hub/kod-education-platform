using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;

/// <summary>
/// <c>GET /api/v1/tickets/{id}/attachments/{attachmentId}</c> and <c>…/thumb</c>.
/// </summary>
internal sealed class DownloadTicketAttachmentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var tickets = TicketService.MapTickets(api);
        tickets.MapGet("{id:guid}/attachments/{attachmentId:guid}", DownloadAttachmentAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        tickets.MapGet("{id:guid}/attachments/{attachmentId:guid}/thumb", DownloadThumbnailAsync).Produces(StatusCodes.Status200OK, contentType: "image/avif");
    }

    /// <summary>
    /// Downloads a file of a request, or a photo in full size.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response (cache headers of photos).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file stream.</returns>
    private static Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAttachmentAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
        => OpenAsync(new DownloadTicketAttachmentQuery(id, attachmentId, Thumbnail: false), handler, response, cancellationToken);

    /// <summary>
    /// Gets the thumbnail of a photo.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response (cache headers of photos).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The thumbnail.</returns>
    private static Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadThumbnailAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
        => OpenAsync(new DownloadTicketAttachmentQuery(id, attachmentId, Thumbnail: true), handler, response, cancellationToken);

    /// <summary>
    /// Opens the file and sets the cache policy of photos.
    /// </summary>
    /// <param name="query">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file or the problem.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> OpenAsync(
        DownloadTicketAttachmentQuery query,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(query, cancellationToken);
        if (result.IsSuccess && result.Value.ContentType == "image/avif")
        {
            response.Headers.CacheControl = DownloadTicketAttachmentHandler.PhotoCacheControl;
        }

        return result.ToFile();
    }
}
