using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;
using ODC.Web.Modules.Notifications.Domain;

namespace ODC.Web.Modules.Notifications.Persistence;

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
