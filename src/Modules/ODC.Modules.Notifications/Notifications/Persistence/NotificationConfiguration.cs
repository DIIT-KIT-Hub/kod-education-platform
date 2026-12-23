using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
        builder.ToTable("notifications", static table => table.HasCheckConstraint("ck_notifications_count", "count >= 1"));
        ModelRules.AsQueue(builder);
        builder.Property(static n => n.Subject).HasMaxLength(Notification.SubjectMaxLength);
        builder.Property(static n => n.Preview).HasMaxLength(Notification.PreviewMaxLength);
        builder.Property(static n => n.Code).HasMaxLength(Notification.CodeMaxLength);
        builder.Property(static n => n.Link).HasMaxLength(Notification.LinkMaxLength);

        // The panel reads the newest of a user; the badge counts the unread ones.
        builder.HasIndex(static n => new { n.UserId, n.CreatedAt });

        // One outbox message tells a person a thing once, even when two deliveries of it run at the same moment; a
        // collected notification changes only while it still names the message it last counted.
        builder.HasIndex(static n => new { n.OriginId, n.UserId, n.Kind }).IsUnique().HasFilter("origin_id IS NOT NULL");
        builder.Property(static n => n.OriginId).IsConcurrencyToken();
        builder.HasIndex(static n => n.UserId).HasFilter("read_at IS NULL").HasDatabaseName("ix_notifications_user_id_unread");

        // A chat finds a person's unread notification and an opened item marks theirs read; a deleted document, chat or
        // article takes everybody's with it (in every organization, for an article): one index, the item first.
        builder.HasIndex(static n => new { n.EntityId, n.UserId });

        // A deleted chat message or comment takes what a notification quotes of it.
        builder.HasIndex(static n => n.SourceId).HasFilter("source_id IS NOT NULL");
        builder.Property(static n => n.SourceId).HasComment("The chat message (this database) or the comment under the news (the master) the preview quotes; no foreign key.");

        // The retention removes the read ones and the old unread ones (NotificationRetentionService).
        builder.HasIndex(static n => n.ReadAt).HasFilter("read_at IS NOT NULL");
        builder.HasIndex(static n => n.CreatedAt).HasFilter("read_at IS NULL").HasDatabaseName("ix_notifications_created_at_unread");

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
