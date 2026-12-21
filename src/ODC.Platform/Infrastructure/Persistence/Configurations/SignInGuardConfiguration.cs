using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="SignInGuard"/> (written with raw SQL by <see cref="SignInGuardStore"/>: keep the column names).
/// </summary>
internal sealed class SignInGuardConfiguration : IEntityTypeConfiguration<SignInGuard>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SignInGuard> builder)
    {
        builder.ToTable("sign_in_guards");
        ModelRules.AsQueue(builder);
        builder.HasKey(static g => g.Key);
        builder.Property(static g => g.Key).HasMaxLength(SignInGuard.KeyLength).IsFixedLength();
        builder.HasIndex(static g => g.WindowEndsAt);
    }
}
