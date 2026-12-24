using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// Maps <see cref="SentNotificationEmail"/>.
/// </summary>
internal sealed class SentNotificationEmailConfiguration : IEntityTypeConfiguration<SentNotificationEmail>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentNotificationEmail> builder)
    {
        builder.ToTable("notification_emails");
        ModelRules.AsQueue(builder);
        builder.Property(static e => e.EntityId).HasComment("The item in the organization's database (a document, a chat) or a request, a news article of the master; no foreign key.");

        // The limits of a person per item and per hour.
        builder.HasIndex(static e => new { e.UserId, e.QueuedAt });

        // The deletion of the old ones.
        builder.HasIndex(static e => e.QueuedAt);
        builder.HasOne<User>().WithMany().HasForeignKey(static e => e.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
