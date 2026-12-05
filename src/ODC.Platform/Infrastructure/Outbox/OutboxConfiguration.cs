using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Maps the outbox and the inbox (the same tables in the master database and in every organization's database).
/// </summary>
internal sealed class OutboxConfiguration : IEntityTypeConfiguration<OutboxMessage>, IEntityTypeConfiguration<InboxMessage>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.Property(static m => m.Id).ValueGeneratedNever();
        builder.Property(static m => m.Type).HasMaxLength(OutboxMessage.MaxTypeLength);
        builder.Property(static m => m.Payload).HasColumnType("jsonb");
        builder.Property(static m => m.Error).HasMaxLength(OutboxMessage.MaxErrorLength);

        // The dispatcher takes the due messages that are neither processed nor dead, oldest first.
        builder.HasIndex(static m => m.NextAttemptAt).HasFilter("processed_at IS NULL AND dead_at IS NULL");
        builder.HasIndex(static m => m.ProcessedAt);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        builder.HasKey(static m => new { m.MessageId, m.Handler });
        builder.Property(static m => m.Handler).HasMaxLength(InboxMessage.MaxHandlerLength);
        builder.HasIndex(static m => m.ProcessedAt);
    }
}
