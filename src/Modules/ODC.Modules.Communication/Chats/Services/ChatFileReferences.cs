using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// Which stored files the messages of the chats name: an attachment, shared by every message it was forwarded to, and the
/// thumbnail of a photo. What none of them names is deleted a month after it was written (<c>StoredFileOrphanService</c>).
/// </summary>
internal sealed class ChatFileReferences : IStoredFileReferences
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> Categories { get; } = [ChatService.StorageCategory];

    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> FindAsync(DbContext db, IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var attachments = db.Set<ChatAttachment>();
        var named = new HashSet<string>(StringComparer.Ordinal);
        named.UnionWith(await attachments.Where(a => keys.Contains(a.StorageKey)).Select(static a => a.StorageKey).Distinct().ToListAsync(cancellationToken));
        named.UnionWith(await attachments.Where(a => a.ThumbnailKey != null && keys.Contains(a.ThumbnailKey)).Select(static a => a.ThumbnailKey!).Distinct().ToListAsync(cancellationToken));
        return named;
    }
}
