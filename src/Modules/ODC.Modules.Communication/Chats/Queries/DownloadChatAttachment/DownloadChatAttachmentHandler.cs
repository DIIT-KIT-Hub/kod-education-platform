using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Queries.DownloadChatAttachment;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="files">The private file storage.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class DownloadChatAttachmentHandler(OrganizationDbContext db, IFileStorage files, ChatService room) : IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadChatAttachmentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var attachmentId = request.AttachmentId;
        var thumbnail = request.Thumbnail;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var attachment = await db.ChatAttachments
            .AsNoTracking()
            .Where(a => a.Id == attachmentId && a.ChatId == chatId && db.Set<ChatMember>().Any(m => m.ChatId == chatId && m.UserId == me))
            .FirstOrDefaultAsync(cancellationToken);
        if (attachment is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        var key = thumbnail && attachment.ThumbnailKey is { } small ? small : attachment.StorageKey;
        var name = attachment.Kind == ChatAttachmentKind.Image ? Path.ChangeExtension(attachment.FileName, ".avif") : attachment.FileName;
        return new DownloadableFile(await files.OpenReadAsync(key, cancellationToken), name, attachment.ContentType);
    }
}
