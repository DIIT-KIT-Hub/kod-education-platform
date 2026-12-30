using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Modules.Communication.Tickets.Services;

/// <summary>
/// Which stored files the requests to the support name (in the master database): an attachment and the thumbnail of a photo.
/// What none of them names is deleted a month after it was written (<c>StoredFileOrphanService</c>).
/// </summary>
internal sealed class TicketStoredFiles : IStoredFileReferences
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> Categories { get; } = [TicketService.StorageCategory];

    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> FindAsync(DbContext db, IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var attachments = db.Set<TicketAttachment>();
        var named = new HashSet<string>(StringComparer.Ordinal);
        named.UnionWith(await attachments.Where(a => keys.Contains(a.StorageKey)).Select(static a => a.StorageKey).ToListAsync(cancellationToken));
        named.UnionWith(await attachments.Where(a => a.ThumbnailKey != null && keys.Contains(a.ThumbnailKey)).Select(static a => a.ThumbnailKey!).ToListAsync(cancellationToken));
        return named;
    }
}
