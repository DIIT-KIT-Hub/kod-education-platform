using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Sends the notifications of a person to their chat. Telegram can read every message of a bot, so a message says in general
/// words what happened and nothing else: no title, number, organization or name, and the button's address holds only the
/// identifier of the notification, which opens nothing without a sign-in.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="transport">The way to Telegram.</param>
/// <param name="links">Takes the link of whoever blocked the bot back.</param>
/// <param name="messages">The limits of the messages.</param>
/// <param name="email">The address of the cabinet.</param>
internal sealed class TelegramMessages(MasterDbContext master, ITelegramTransport transport, TelegramLinks links, ChannelMessages messages, IOptions<EmailOptions> email)
{
    /// <summary>
    /// Sends a notification to the chat of its recipient.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="recipient">The recipient.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<DeliveryOutcome> DeliverAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(recipient);
        if (!recipient.IsActive || await master.TelegramLinks.AsNoTracking().FirstOrDefaultAsync(l => l.UserId == recipient.UserId, cancellationToken) is not { } link)
        {
            return DeliveryOutcome.Skipped;
        }

        var reservation = await messages.ReserveAsync(NotificationChannel.Telegram, notification, recipient.UserId, cancellationToken);
        if (reservation != ChannelReservation.Granted)
        {
            return reservation == ChannelReservation.AlreadySent ? DeliveryOutcome.Sent : DeliveryOutcome.Skipped;
        }

        TelegramOutcome outcome;
        try
        {
            var (text, button) = EmailLayout.InLanguage(recipient.Language, () => (NotificationTitles.Of(notification.Kind, notification.Count), Texts.T("Відкрити кабінет")));
            var url = $"{email.Value.SiteUrl.TrimEnd('/')}{NotificationLinks.OpenPath}{notification.Id}";
            outcome = await transport.SendAsync(link.ChatId, text, new TelegramButton(button, url), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Review R4-E06: a failure nobody foresaw left the record, and the next attempt took the message for sent.
            await messages.ReleaseAsync(NotificationChannel.Telegram, notification.Id, recipient.UserId);
            throw;
        }

        if (outcome == TelegramOutcome.Taken)
        {
            return DeliveryOutcome.Sent;
        }

        await messages.ReleaseAsync(NotificationChannel.Telegram, notification.Id, recipient.UserId);
        if (outcome == TelegramOutcome.Blocked)
        {
            await links.UnlinkAsync(recipient.UserId, "бота заблоковано в Telegram", CancellationToken.None);
        }

        return outcome == TelegramOutcome.Unavailable ? DeliveryOutcome.Retry : DeliveryOutcome.Skipped;
    }
}
