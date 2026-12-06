using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;

/// <summary>
/// Deletes them.
/// </summary>
/// <param name="inbox">The user's notifications.</param>
internal sealed class DeleteReadNotificationsHandler(NotificationInbox inbox) : IRequestHandler<DeleteReadNotificationsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteReadNotificationsCommand request, CancellationToken cancellationToken)
    {
        await inbox.ChangeEverywhereAsync(
            async (db, me) =>
            {
                var read = await db.Notifications.Where(n => n.UserId == me && n.ReadAt != null).ToListAsync(cancellationToken);
                if (read.Count > 0)
                {
                    db.Notifications.RemoveRange(read);
                    await db.SaveChangesAsync(cancellationToken);
                }
            },
            cancellationToken);
        return Result.Success();
    }
}
