using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Push.Persistence;

/// <summary>
/// Maps <see cref="PushSubscription"/>: a browser belongs to one account at a time.
/// </summary>
internal sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("push_subscriptions", static table => table.HasCheckConstraint("ck_push_subscriptions_failures", "failures >= 0"));
        ModelRules.UpdatedInPlace(builder);
        builder.Property(static s => s.Endpoint).HasMaxLength(PushSubscription.EndpointMaxLength);
        builder.Property(static s => s.P256dh).HasColumnName("p256dh").HasMaxLength(PushSubscription.P256dhMaxLength);
        builder.Property(static s => s.Auth).HasMaxLength(PushSubscription.AuthMaxLength);
        builder.Property(static s => s.Browser).HasMaxLength(PushSubscription.BrowserMaxLength);
        builder.HasIndex(static s => s.Endpoint).IsUnique();
        builder.HasIndex(static s => new { s.UserId, s.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(static s => s.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
