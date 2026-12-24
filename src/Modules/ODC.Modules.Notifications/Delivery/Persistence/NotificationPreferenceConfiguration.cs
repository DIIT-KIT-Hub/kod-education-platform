using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// Maps <see cref="NotificationPreference"/>: at most one row per account and category.
/// </summary>
internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", static table =>
        {
            // Only the e-mails have a digest.
            table.HasCheckConstraint("ck_notification_preferences_push_at_once", "push <> 'Digest'");
            table.HasCheckConstraint("ck_notification_preferences_telegram_at_once", "telegram <> 'Digest'");
        });
        builder.HasKey(static p => new { p.UserId, p.Category });
        builder.HasOne<User>().WithMany().HasForeignKey(static p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
