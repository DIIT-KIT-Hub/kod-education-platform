using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Auditing;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the chain of the audit trail (the same tables in the master and in every organization's database).
/// </summary>
internal sealed class AuditChainConfiguration : IEntityTypeConfiguration<AuditLink>, IEntityTypeConfiguration<AuditCheckpoint>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditLink> builder)
    {
        builder.ToTable("audit_links", static t => t.HasCheckConstraint("ck_audit_links_hash", "octet_length(hash) = 32"));
        builder.HasKey(static l => l.Sequence);
        builder.Property(static l => l.Sequence).ValueGeneratedNever();
        builder.Property(static l => l.EntryId).HasComment("The entry (audit_entries.id); no foreign key: a link outlives an entry removed past the trigger, and the verification names the removal.");
        builder.HasIndex(static l => l.EntryId).IsUnique();
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditCheckpoint> builder)
    {
        builder.ToTable("audit_checkpoints", static t =>
        {
            t.HasCheckConstraint("ck_audit_checkpoints_hash", "octet_length(hash) = 32");
            t.HasCheckConstraint("ck_audit_checkpoints_seal", "octet_length(seal) = 32");
        });
        builder.Property(static c => c.Id).ValueGeneratedNever();
        builder.Property(static c => c.KeyId).HasMaxLength(AuditCheckpoint.KeyIdLength).UseCollation("C");
        builder.HasIndex(static c => c.Sequence);
    }
}
