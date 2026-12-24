using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the audit trail.
/// </summary>
internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.Property(static e => e.Action).HasMaxLength(64).UseCollation("C");
        builder.Property(static e => e.UserId).HasComment("The account (users of the master) that acted; no foreign key: an organization's trail lives in another database, and an entry outlives its account.");
        builder.Property(static e => e.UserName).HasMaxLength(256);
        builder.Property(static e => e.EntityType).HasMaxLength(64);
        builder.Property(static e => e.EntityId).HasMaxLength(64);
        builder.Property(static e => e.Details).HasMaxLength(2000);
        builder.Property(static e => e.IpAddress).HasMaxLength(64);
        builder.Property(static e => e.TraceId).HasMaxLength(AuditEntry.TraceIdLength).UseCollation("C");
        builder.Property(static e => e.UserAgent).HasMaxLength(AuditEntry.MaxUserAgentLength);
        builder.Property(static e => e.Changes).HasColumnType("jsonb");
        builder.HasIndex(static e => e.OccurredAt);
        builder.HasIndex(static e => e.Action);

        // The card of an organization reads the platform's entries about it, newest first.
        builder.HasIndex(static e => new { e.EntityId, e.OccurredAt }).HasFilter("entity_type = 'Organization'").HasDatabaseName("ix_audit_entries_organization");

        // The history of a document and the last hour of its downloads read the entries about it. A model name of its own:
        // without one it would be the index above.
        builder.HasIndex(static e => new { e.EntityId, e.OccurredAt }, "ix_audit_entries_document").HasFilter("entity_type = 'Document'").HasDatabaseName("ix_audit_entries_document");

        // The trace identifier a person reports (the traceId of an answer) finds the entries of that request.
        builder.HasIndex(static e => e.TraceId).HasFilter("trace_id IS NOT NULL");

        // The search of the trail (ListAuditEntries: the name, the details or the address contain the term) reads these
        // instead of the whole trail, the largest table of every database. The names are given twice: the naming convention
        // would replace the model's name in the database.
        builder.HasIndex(static e => e.UserName, "ix_audit_entries_user_name_trgm").HasDatabaseName("ix_audit_entries_user_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(static e => e.Details, "ix_audit_entries_details_trgm").HasDatabaseName("ix_audit_entries_details_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(static e => e.IpAddress, "ix_audit_entries_ip_address_trgm").HasDatabaseName("ix_audit_entries_ip_address_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}
