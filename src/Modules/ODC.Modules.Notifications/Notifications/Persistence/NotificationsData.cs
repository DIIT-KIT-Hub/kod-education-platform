using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Notifications.Persistence;

/// <summary>
/// The Notifications module's sets of the database contexts (internal: no other module reads them).
/// </summary>
internal static class NotificationsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the notifications.
        /// </summary>
        public DbSet<Notification> Notifications => db.Set<Notification>();
    }
}
