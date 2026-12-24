using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// Maps <see cref="NotificationDelivery"/>: at most one per notification and channel; it goes with its notification.
/// </summary>
internal sealed class NotificationDeliveryConfiguration : IEntityTypeConfiguration<NotificationDelivery>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NotificationDelivery> builder)
    {
        builder.ToTable("notification_deliveries");
        ModelRules.AsQueue(builder);
        builder.HasIndex(static d => new { d.NotificationId, d.Channel }).IsUnique();

        // The queue: the waiting ones, the oldest first.
        builder.HasIndex(static d => d.CreatedAt).HasFilter("state = 'Waiting'").HasDatabaseName("ix_notification_deliveries_created_at_waiting");
        builder.HasOne<Notification>().WithMany().HasForeignKey(static d => d.NotificationId).OnDelete(DeleteBehavior.Cascade);
    }
}
