using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.MarkAllNotificationsRead;

/// <summary>
/// Marks them.
/// </summary>
/// <param name="inbox">The user's notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class MarkAllNotificationsReadHandler(NotificationInbox inbox, TimeProvider timeProvider)
    : IRequestHandler<MarkAllNotificationsReadCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(MarkAllNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        var moment = timeProvider.GetUtcNow();
        await inbox.ChangeEverywhereAsync(
            async (db, me) =>
            {
                var unread = await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null).ToListAsync(cancellationToken);
                if (unread.Count > 0)
                {
                    unread.ForEach(n => n.MarkRead(moment));
                    await db.SaveChangesAsync(cancellationToken);
                }
            },
            cancellationToken);
        return Result.Success();
    }
}
