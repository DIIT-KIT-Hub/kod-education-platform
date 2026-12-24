using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Delivery.Persistence;

/// <summary>
/// Maps <see cref="NotificationDigest"/>: one row per account, claimed and finished once a day.
/// </summary>
internal sealed class NotificationDigestConfiguration : IEntityTypeConfiguration<NotificationDigest>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NotificationDigest> builder)
    {
        builder.ToTable("notification_digests");
        ModelRules.UpdatedInPlace(builder);
        builder.HasKey(static d => d.UserId);
        builder.Property(static d => d.UserId).ValueGeneratedNever();

        // A server whose claim ran out and was taken over must not send the digest too.
        builder.Property(static d => d.ClaimedUntil).IsConcurrencyToken();
        builder.HasOne<User>().WithOne().HasForeignKey<NotificationDigest>(static d => d.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
