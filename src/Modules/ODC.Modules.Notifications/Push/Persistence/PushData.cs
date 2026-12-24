using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Push.Persistence;

/// <summary>
/// The sets of the push notifications (internal: no other module reads them).
/// </summary>
internal static class PushData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the browsers the notifications are turned on in.
        /// </summary>
        public DbSet<PushSubscription> PushSubscriptions => db.Set<PushSubscription>();
    }
}
