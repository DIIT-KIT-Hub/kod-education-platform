using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;

/// <summary>
/// Deletes it.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="inbox">The user's notifications.</param>
internal sealed class DeleteNotificationHandler(OrganizationDbContext db, NotificationInbox inbox) : IRequestHandler<DeleteNotificationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteNotificationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var notification = await inbox.FindOwnAsync(request.Id, cancellationToken);
        if (notification is null)
        {
            return NotificationInbox.NotFound();
        }

        db.Notifications.Remove(notification);
        await inbox.SaveAsync(cancellationToken);
        return Result.Success();
    }
}
