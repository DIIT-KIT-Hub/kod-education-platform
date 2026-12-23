using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Persistence.Contexts;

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
        ModelRules.AsQueue(builder);
        builder.Property(static m => m.Id).ValueGeneratedNever();
        builder.Property(static m => m.Type).HasMaxLength(OutboxMessage.MaxTypeLength);
        builder.Property(static m => m.Payload).HasColumnType("jsonb");
        builder.Property(static m => m.Error).HasMaxLength(OutboxMessage.MaxErrorLength);
        builder.Property(static m => m.TraceParent).HasMaxLength(OutboxMessage.TraceParentLength);

        // The dispatcher takes the due messages that are neither processed nor dead, oldest first.
        // The dispatcher's sweep counts the waiting and the dead ones with them; the cleanup removes by both moments.
        builder.HasIndex(static m => m.NextAttemptAt).HasFilter("processed_at IS NULL AND dead_at IS NULL");
        builder.HasIndex(static m => m.ProcessedAt).HasFilter("processed_at IS NOT NULL");
        builder.HasIndex(static m => m.DeadAt).HasFilter("dead_at IS NOT NULL");

        // A delivery looks up the first messages still due of the batches it delivers (review R4-Q01).
        builder.HasIndex(static m => m.Batch).HasFilter("goes_first AND processed_at IS NULL AND dead_at IS NULL");
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        ModelRules.AsQueue(builder);
        builder.HasKey(static m => new { m.MessageId, m.Handler });
        builder.Property(static m => m.Handler).HasMaxLength(InboxMessage.MaxHandlerLength);
        builder.HasIndex(static m => m.ProcessedAt);
    }
}
