using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Auth.Activation.Persistence;

/// <summary>
/// Maps <see cref="ActivationChallenge"/>.
/// </summary>
internal sealed class ActivationChallengeConfiguration : IEntityTypeConfiguration<ActivationChallenge>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ActivationChallenge> builder)
    {
        builder.ToTable("activation_challenges");
        ModelRules.AsQueue(builder);
        builder.Property(static c => c.EmailHash).HasMaxLength(ActivationChallenge.EmailHashLength).IsFixedLength();
        builder.Property(static c => c.ProtectedCode).HasMaxLength(512);
        builder.Property(static c => c.VerifiedBrowser).HasMaxLength(ActivationChallenge.EmailHashLength).IsFixedLength();
        builder.Property(static c => c.Source).HasMaxLength(ActivationChallenge.EmailHashLength).IsFixedLength();

        // PostgreSQL "xmin": a write of a request that another one changed meanwhile fails instead of overwriting it (the
        // checks of one address are serialized by an advisory lock as well).
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static c => new { c.EmailHash, c.CreatedAt });
        builder.HasIndex(static c => c.CreatedAt);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(static c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
