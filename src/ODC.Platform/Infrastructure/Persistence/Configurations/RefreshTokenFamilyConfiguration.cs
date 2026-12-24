using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="RefreshTokenFamily"/>.
/// </summary>
internal sealed class RefreshTokenFamilyConfiguration : IEntityTypeConfiguration<RefreshTokenFamily>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RefreshTokenFamily> builder)
    {
        // A key is bound whole, and only a bound one is ever confirmed: half a binding would be a sign-in nothing renews.
        builder.ToTable("refresh_token_families", static table => table.HasCheckConstraint(
            "ck_refresh_token_families_binding",
            "(bound_key IS NULL) = (bound_algorithm IS NULL) AND (bound_key IS NULL) = (bound_at IS NULL) AND (binding_confirmed_at IS NULL OR bound_key IS NOT NULL)"));

        // Every rotation rewrites the row: its columns are not indexed (the cleanup reads the table whole), so the new
        // version stays on its page.
        ModelRules.UpdatedInPlace(builder);
        builder.Property(static f => f.ProtectedKey).HasMaxLength(512);

        // A rotation updates the row only while it still holds the presented generation: of parallel refreshes one wins.
        builder.Property(static f => f.Generation).IsConcurrencyToken();
        builder.Property(static f => f.SecurityStamp).HasMaxLength(256);
        builder.Property(static f => f.AuthenticationMethod).HasMaxLength(32);
        builder.Property(static f => f.IpAddress).HasMaxLength(64);
        builder.Property(static f => f.UserAgent).HasMaxLength(RefreshTokenFamily.UserAgentMaxLength);
        builder.Property(static f => f.BoundKey).HasMaxLength(DeviceKey.MaxLength);
        builder.Ignore(static f => f.NeedsDeviceProof);
        builder.HasIndex(static f => f.UserId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(static f => f.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
