using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Notifications.Persistence;

/// <summary>
/// Maps the notifications of users.
/// </summary>
internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");
        builder.Property(static n => n.Subject).HasMaxLength(Notification.SubjectMaxLength);
        builder.Property(static n => n.Preview).HasMaxLength(Notification.PreviewMaxLength);
        builder.Property(static n => n.Code).HasMaxLength(Notification.CodeMaxLength);
        builder.Property(static n => n.Link).HasMaxLength(Notification.LinkMaxLength);

        // The panel reads the newest of a user; the badge counts the unread ones; a chat finds its unread notification.
        builder.HasIndex(static n => new { n.UserId, n.CreatedAt });
        builder.HasIndex(static n => new { n.UserId, n.EntityId });

        // One outbox message tells a person a thing once, even when two deliveries of it run at the same moment; a
        // collected notification changes only while it still names the message it last counted.
        builder.HasIndex(static n => new { n.OriginId, n.UserId, n.Kind }).IsUnique().HasFilter("origin_id IS NOT NULL");
        builder.Property(static n => n.OriginId).IsConcurrencyToken();
        builder.HasIndex(static n => n.UserId).HasFilter("read_at IS NULL").HasDatabaseName("ix_notifications_user_id_unread");

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static n => n.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static n => n.Actor)
            .WithMany()
            .HasForeignKey(static n => n.ActorId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
