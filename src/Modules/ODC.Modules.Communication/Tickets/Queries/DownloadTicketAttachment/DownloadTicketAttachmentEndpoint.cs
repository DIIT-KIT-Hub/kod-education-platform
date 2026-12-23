using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;

/// <summary>
/// <c>GET /api/v1/tickets/{id}/attachments/{attachmentId}</c>.
/// </summary>
internal sealed class DownloadTicketAttachmentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/attachments/{attachmentId:guid}", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads a file of a request, or a photo in full size.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file stream.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadTicketAttachmentQuery(id, attachmentId, Thumbnail: false), cancellationToken)).ToRevalidatedPhoto(response, attachmentId, thumbnail: false);
}
