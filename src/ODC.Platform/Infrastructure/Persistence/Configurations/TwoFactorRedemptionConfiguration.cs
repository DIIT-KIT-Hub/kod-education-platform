using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="TwoFactorRedemption"/> (written with raw SQL by <see cref="TwoFactorRedemptions"/>: keep the column
/// names).
/// </summary>
internal sealed class TwoFactorRedemptionConfiguration : IEntityTypeConfiguration<TwoFactorRedemption>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TwoFactorRedemption> builder)
    {
        builder.ToTable("two_factor_redemptions");
        ModelRules.AsQueue(builder);
        builder.HasKey(static r => r.TokenId);
        builder.Property(static r => r.TokenId).HasMaxLength(TwoFactorRedemption.TokenIdMaxLength);
        builder.HasIndex(static r => r.ExpiresAt);
    }
}
