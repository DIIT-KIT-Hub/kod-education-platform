using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;

/// <summary>
/// Marks it.
/// </summary>
/// <param name="inbox">The user's notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class MarkNotificationReadHandler(NotificationInbox inbox, TimeProvider timeProvider) : IRequestHandler<MarkNotificationReadCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var notification = await inbox.FindOwnAsync(request.Id, cancellationToken);
        if (notification is null)
        {
            return NotificationInbox.NotFound();
        }

        if (notification.MarkRead(timeProvider.GetUtcNow()))
        {
            await inbox.SaveAsync(cancellationToken);
        }

        return Result.Success();
    }
}
