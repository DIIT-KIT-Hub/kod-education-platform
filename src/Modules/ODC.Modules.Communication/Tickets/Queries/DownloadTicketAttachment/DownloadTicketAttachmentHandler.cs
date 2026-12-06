using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;

/// <summary>
/// Opens the file when the user may see the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
/// <param name="files">The private file storage.</param>
internal sealed class DownloadTicketAttachmentHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk, IFileStorage files) : IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The caching policy of photos: an attachment never changes under its identifier.
    /// </summary>
    internal const string PhotoCacheControl = "internal, max-age=31536000, immutable";

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadTicketAttachmentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return TicketService.NotFound();
        }

        var (id, attachmentId) = (request.TicketId, request.AttachmentId);
        var handler = desk.IsHandler;
        var attachment = await db.TicketAttachments
            .AsNoTracking()
            .Where(a => a.Id == attachmentId && a.TicketId == id && db.Set<Ticket>().Any(t => t.Id == id && (handler || t.AuthorId == me)))
            .FirstOrDefaultAsync(cancellationToken);
        if (attachment is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        var key = request.Thumbnail && attachment.ThumbnailKey is { } small ? small : attachment.StorageKey;
        var name = attachment.ThumbnailKey is null ? attachment.FileName : Path.ChangeExtension(attachment.FileName, ".avif");
        return new DownloadableFile(await files.OpenReadAsync(key, cancellationToken), name, attachment.ContentType);
    }
}
