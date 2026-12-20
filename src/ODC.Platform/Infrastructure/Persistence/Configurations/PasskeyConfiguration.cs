using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the passkeys of the accounts (master database).
/// </summary>
internal sealed class PasskeyConfiguration : IEntityTypeConfiguration<Passkey>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Passkey> builder)
    {
        builder.ToTable("passkeys");
        builder.Property(static p => p.CredentialId).HasMaxLength(Passkey.CredentialIdMaxLength);
        builder.Property(static p => p.Name).HasMaxLength(Passkey.NameMaxLength);
        builder.Property(static p => p.Transports).HasMaxLength(256);

        // One credential signs in to one account.
        builder.HasIndex(static p => p.CredentialId).IsUnique().HasDatabaseName(Passkey.CredentialIndex);
        builder.HasIndex(static p => p.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(static p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
