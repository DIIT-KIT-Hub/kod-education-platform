using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// The sets of the delivery outside the cabinet (internal: no other module reads them).
/// </summary>
internal static class DeliveryData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the immediate deliveries.
        /// </summary>
        public DbSet<NotificationDelivery> NotificationDeliveries => db.Set<NotificationDelivery>();
    }

    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the settings of the accounts.
        /// </summary>
        public DbSet<NotificationSettings> NotificationSettings => db.Set<NotificationSettings>();

        /// <summary>
        /// Gets what the accounts chose per category.
        /// </summary>
        public DbSet<NotificationPreference> NotificationPreferences => db.Set<NotificationPreference>();

        /// <summary>
        /// Gets where the digests of the accounts stand.
        /// </summary>
        public DbSet<NotificationDigest> NotificationDigests => db.Set<NotificationDigest>();

        /// <summary>
        /// Gets the immediate e-mails queued lately.
        /// </summary>
        public DbSet<SentNotificationEmail> SentNotificationEmails => db.Set<SentNotificationEmail>();

        /// <summary>
        /// Gets the messages of the other channels sent lately.
        /// </summary>
        public DbSet<SentChannelMessage> SentChannelMessages => db.Set<SentChannelMessage>();
    }
}
