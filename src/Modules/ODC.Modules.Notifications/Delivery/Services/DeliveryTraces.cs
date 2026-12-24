using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// What goes with an erased account: its settings, its choices, the state of its digest, the records of its
/// e-mails and messages, the browsers it turned the notifications on in and its Telegram chat.
/// </summary>
/// <param name="master">The master database.</param>
internal sealed class DeliveryTraces(MasterDbContext master) : IAccountTraces
{
    /// <inheritdoc />
    public async Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        master.NotificationSettings.RemoveRange(await master.NotificationSettings.Where(s => s.UserId == userId).ToListAsync(cancellationToken));
        master.NotificationPreferences.RemoveRange(await master.NotificationPreferences.Where(p => p.UserId == userId).ToListAsync(cancellationToken));
        master.NotificationDigests.RemoveRange(await master.NotificationDigests.Where(d => d.UserId == userId).ToListAsync(cancellationToken));
        master.SentNotificationEmails.RemoveRange(await master.SentNotificationEmails.Where(e => e.UserId == userId).ToListAsync(cancellationToken));
        master.SentChannelMessages.RemoveRange(await master.SentChannelMessages.Where(m => m.UserId == userId).ToListAsync(cancellationToken));
        master.PushSubscriptions.RemoveRange(await master.PushSubscriptions.Where(s => s.UserId == userId).ToListAsync(cancellationToken));
        master.TelegramLinks.RemoveRange(await master.TelegramLinks.Where(l => l.UserId == userId).ToListAsync(cancellationToken));
        master.TelegramLinkCodes.RemoveRange(await master.TelegramLinkCodes.Where(c => c.UserId == userId).ToListAsync(cancellationToken));
    }
}
