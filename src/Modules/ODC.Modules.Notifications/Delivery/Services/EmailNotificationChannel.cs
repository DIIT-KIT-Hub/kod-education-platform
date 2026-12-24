using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// The channel of e-mails.
/// </summary>
/// <param name="emails">The queue of e-mails.</param>
/// <param name="services">The scope's services: what composes and limits the e-mails is created only by a delivery.</param>
internal sealed class EmailNotificationChannel(IEmailOutbox emails, IServiceProvider services) : INotificationChannel
{
    /// <inheritdoc />
    public NotificationChannel Channel => NotificationChannel.Email;

    /// <inheritdoc />
    public bool IsEnabled => emails.IsEnabled;

    /// <inheritdoc />
    /// <remarks>A new request is e-mailed to everybody who handles requests by the module that keeps the requests: another
    /// e-mail about it would be the second one.</remarks>
    public bool Carries(NotificationKind kind) => kind is not NotificationKind.TicketCreated;

    /// <inheritdoc />
    public Task<DeliveryOutcome> DeliverAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken)
        => services.GetRequiredService<ImmediateEmails>().QueueAsync(notification, recipient, cancellationToken);
}
