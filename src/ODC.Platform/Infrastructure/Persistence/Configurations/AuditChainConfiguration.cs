using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Auditing;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the chain of the audit trail (the same tables in the master and in every organization's database).
/// </summary>
internal sealed class AuditChainConfiguration : IEntityTypeConfiguration<AuditLink>, IEntityTypeConfiguration<AuditCheckpoint>, IEntityTypeConfiguration<QuarantinedAuditLink>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditLink> builder)
    {
        builder.ToTable("audit_links", static t =>
        {
            t.HasCheckConstraint("ck_audit_links_hash", "octet_length(hash) = 32");

            // Half of what bigint holds: a number that leaves the chain nowhere to go is refused (audit finding DB-08).
            t.HasCheckConstraint("ck_audit_links_sequence", "sequence > 0 AND sequence < 4611686018427387904");
        });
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
            t.HasCheckConstraint("ck_audit_checkpoints_sequence", "sequence >= 0 AND sequence < 4611686018427387904");
        });
        builder.Property(static c => c.Id).ValueGeneratedNever();
        builder.Property(static c => c.KeyId).HasMaxLength(AuditCheckpoint.KeyIdLength).UseCollation("C");

        // The kind first (review R5-C07): every lookup by the number names the kind too, and there are thousands of periodic
        // checkpoints to an archive's one. The trigger of audit_links asks for the archive's once per link it deletes.
        builder.HasIndex(static c => new { c.Kind, c.Sequence }).HasDatabaseName("ix_audit_checkpoints_kind_sequence");
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<QuarantinedAuditLink> builder)
    {
        builder.ToTable("audit_links_quarantine");
        builder.Property(static l => l.Id).ValueGeneratedNever();
        builder.HasIndex(static l => l.Sequence);
    }
}
