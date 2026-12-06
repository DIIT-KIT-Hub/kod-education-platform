using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Queries.DownloadChatAttachment;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class DownloadChatAttachmentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var chats = ChatService.MapChats(api);
        chats.MapGet("{id:guid}/attachments/{attachmentId:guid}", DownloadAttachmentAsync).Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
        chats.MapGet("{id:guid}/attachments/{attachmentId:guid}/thumb", DownloadThumbnailAsync).Produces(StatusCodes.Status200OK, contentType: "image/avif");
    }

    /// <summary>
    /// Downloads a file of a message, or a photo in full size.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response (cache headers of photos).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file stream.</returns>
    private static Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAttachmentAsync(Guid id, Guid attachmentId, IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>> handler, HttpResponse response, CancellationToken cancellationToken)
        => OpenAsync(new DownloadChatAttachmentQuery(id, attachmentId, false), handler, response, cancellationToken);

    /// <summary>
    /// Gets the thumbnail of a photo.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response (cache headers of photos).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The thumbnail stream.</returns>
    private static Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadThumbnailAsync(Guid id, Guid attachmentId, IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>> handler, HttpResponse response, CancellationToken cancellationToken)
        => OpenAsync(new DownloadChatAttachmentQuery(id, attachmentId, true), handler, response, cancellationToken);

    /// <summary>
    /// Opens the file and sets the cache policy of photos: an attachment never changes under its identifier.
    /// </summary>
    /// <param name="query">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file or the problem.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> OpenAsync(DownloadChatAttachmentQuery query, IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>> handler, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(query, cancellationToken);
        if (result.IsSuccess && result.Value.ContentType == "image/avif")
        {
            response.Headers.CacheControl = "private, max-age=31536000, immutable";
        }

        return result.ToFile();
    }
}
