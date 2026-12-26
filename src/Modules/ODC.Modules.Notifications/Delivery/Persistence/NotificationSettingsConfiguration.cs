using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// Maps <see cref="NotificationSettings"/>: at most one row per account.
/// </summary>
internal sealed class NotificationSettingsConfiguration : IEntityTypeConfiguration<NotificationSettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NotificationSettings> builder)
    {
        builder.ToTable("notification_settings", static table => table.HasCheckConstraint("ck_notification_settings_digest_hour", "digest_hour BETWEEN 0 AND 23"));
        builder.HasKey(static s => s.UserId);
        builder.Property(static s => s.UserId).ValueGeneratedNever();
        builder.Property(static s => s.Revision).IsConcurrencyToken();
        builder.HasOne<User>().WithOne().HasForeignKey<NotificationSettings>(static s => s.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
