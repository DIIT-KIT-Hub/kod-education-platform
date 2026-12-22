using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Maps <see cref="OutboxEmail"/>.
/// </summary>
internal sealed class OutboxEmailConfiguration : IEntityTypeConfiguration<OutboxEmail>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OutboxEmail> builder)
    {
        builder.ToTable("email_outbox", static table => table.HasCheckConstraint("ck_email_outbox_priority", "priority BETWEEN 0 AND 2"));
        builder.Property(static e => e.Priority).HasComment("0: codes and security notices, 1: invitations, 2: other notices (EmailPriority).");
        ModelRules.AsQueue(builder);
        builder.Property(static e => e.LastError).HasMaxLength(OutboxEmail.MaxErrorLength);

        // The sender takes the due messages by priority, some of them oldest first (SmtpEmailSender).
        builder.HasIndex(static e => new { e.FailedAt, e.NextAttemptAt });
    }
}
