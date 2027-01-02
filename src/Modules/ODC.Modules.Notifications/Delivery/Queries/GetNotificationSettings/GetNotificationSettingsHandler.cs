using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Queries.GetNotificationSettings;

/// <summary>
/// Reads the settings, the defaults in place of what the person never chose.
/// </summary>
/// <param name="accounts">The accounts with their preferences.</param>
/// <param name="emails">Whether the server sends e-mails.</param>
/// <param name="channels">Which other channels the server can use.</param>
/// <param name="currentUser">The person.</param>
internal sealed class GetNotificationSettingsHandler(DeliveryRecipients accounts, IEmailOutbox emails, IEnumerable<INotificationChannel> channels, ICurrentUser currentUser)
    : IRequestHandler<GetNotificationSettingsQuery, Result<NotificationSettingsDto>>
{
    /// <inheritdoc />
    public async Task<Result<NotificationSettingsDto>> HandleAsync(GetNotificationSettingsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || !(await accounts.ReadAsync([me], cancellationToken)).TryGetValue(me, out var account))
        {
            return Error.Unauthorized();
        }

        var chosen = account.Preferences;
        return new NotificationSettingsDto(
            chosen.EmailEnabled,
            chosen.DigestHour,
            chosen.EmailModeOf(NotificationCategory.DocumentsAction),
            chosen.EmailModeOf(NotificationCategory.DocumentsProgress),
            chosen.EmailModeOf(NotificationCategory.Chats),
            chosen.EmailModeOf(NotificationCategory.News),
            chosen.EmailModeOf(NotificationCategory.Requests),
            chosen.EmailModeOf(NotificationCategory.Exchange),
            chosen.EmailModeOf(NotificationCategory.Deals),
            account.EmailConfirmed,
            emails.IsEnabled,
            Describe(NotificationChannel.Push, chosen.PushConnected, chosen.PushModeOf),
            Describe(NotificationChannel.Telegram, chosen.TelegramConnected, chosen.TelegramModeOf),
            chosen.Revision);
    }

    /// <summary>
    /// Describes a channel other than e-mail.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="connected">Whether the person connected it.</param>
    /// <param name="modeOf">The chosen mode of a category.</param>
    /// <returns>The settings of the channel.</returns>
    private ChannelSettingsDto Describe(NotificationChannel channel, bool connected, Func<NotificationCategory, DeliveryMode> modeOf) => new(
        channels.Any(c => c.Channel == channel && c.IsEnabled),
        connected,
        modeOf(NotificationCategory.DocumentsAction) == DeliveryMode.Immediately,
        modeOf(NotificationCategory.DocumentsProgress) == DeliveryMode.Immediately,
        modeOf(NotificationCategory.Chats) == DeliveryMode.Immediately,
        modeOf(NotificationCategory.News) == DeliveryMode.Immediately,
        modeOf(NotificationCategory.Requests) == DeliveryMode.Immediately,
        modeOf(NotificationCategory.Exchange) == DeliveryMode.Immediately,
        modeOf(NotificationCategory.Deals) == DeliveryMode.Immediately);
}
