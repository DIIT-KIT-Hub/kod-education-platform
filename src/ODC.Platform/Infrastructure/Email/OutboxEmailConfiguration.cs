using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Maps <see cref="OutboxEmail"/>.
/// </summary>
internal sealed class OutboxEmailConfiguration : IEntityTypeConfiguration<OutboxEmail>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OutboxEmail> builder)
    {
        builder.ToTable("email_outbox");
        builder.Property(static e => e.LastError).HasMaxLength(OutboxEmail.MaxErrorLength);

        // The sender takes the due messages oldest first.
        builder.HasIndex(static e => new { e.FailedAt, e.NextAttemptAt });
    }
}
