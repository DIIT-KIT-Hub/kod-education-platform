using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// Maps <see cref="SentChannelMessage"/>.
/// </summary>
internal sealed class SentChannelMessageConfiguration : IEntityTypeConfiguration<SentChannelMessage>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentChannelMessage> builder)
    {
        builder.ToTable("notification_messages");
        ModelRules.AsQueue(builder);
        builder.Property(static m => m.EntityId).HasComment("The item in the organization's database (a document, a chat) or a request, a news article of the master; no foreign key.");

        // The limits of a person per channel, item and hour.
        builder.HasIndex(static m => new { m.UserId, m.Channel, m.SentAt });

        // The deletion of the old ones.
        builder.HasIndex(static m => m.SentAt);
        builder.HasOne<User>().WithMany().HasForeignKey(static m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
