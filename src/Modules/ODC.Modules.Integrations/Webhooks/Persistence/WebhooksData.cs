using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Integrations.Webhooks.Persistence;

/// <summary>
/// The sets of the webhooks in the organization's database.
/// </summary>
internal static class WebhooksData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the webhooks.
        /// </summary>
        public DbSet<WebhookSubscription> WebhookSubscriptions => db.Set<WebhookSubscription>();

        /// <summary>
        /// Gets the deliveries of the webhooks.
        /// </summary>
        public DbSet<WebhookDelivery> WebhookDeliveries => db.Set<WebhookDelivery>();
    }
}
