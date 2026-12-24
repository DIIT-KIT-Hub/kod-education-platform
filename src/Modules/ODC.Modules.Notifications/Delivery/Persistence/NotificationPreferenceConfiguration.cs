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
        builder.ToTable("notification_preferences");
        builder.HasKey(static p => new { p.UserId, p.Category });
        builder.HasOne<User>().WithMany().HasForeignKey(static p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
