using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// What goes with an erased account: its settings, its choices, the state of its digest and the records of its e-mails.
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
    }
}
