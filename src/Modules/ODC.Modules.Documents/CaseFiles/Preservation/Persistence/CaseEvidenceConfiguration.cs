using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Persistence;

/// <summary>
/// Maps the evidence records of the cases and the files they cover.
/// </summary>
internal sealed class CaseEvidenceConfiguration : IEntityTypeConfiguration<CaseEvidence>, IEntityTypeConfiguration<CaseEvidenceFile>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CaseEvidence> builder)
    {
        builder.ToTable("case_evidence", static table =>
        {
            table.HasCheckConstraint(
                "ck_case_evidence_record",
                "num_nulls(record, inventory, digest, first_stamped_at, last_stamped_at, authority, authority_valid_until, renew_at) IN (0, 8)");
            table.HasCheckConstraint("ck_case_evidence_failure", "num_nulls(failure, failed_at, next_attempt_at) IN (0, 3)");
            table.HasCheckConstraint("ck_case_evidence_counts", "file_count >= 0 AND renewal_count >= 0 AND failed_attempts >= 0");
        });
        builder.HasKey(static e => e.CaseFileId);
        builder.Property(static e => e.CaseFileId).ValueGeneratedNever();
        builder.Property(static e => e.Authority).HasMaxLength(CaseEvidence.AuthorityMaxLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static e => e.RenewAt);
        builder.HasOne<CaseFile>().WithOne().HasForeignKey<CaseEvidence>(static e => e.CaseFileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany<CaseEvidenceFile>().WithOne().HasForeignKey(static f => f.CaseFileId).OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CaseEvidenceFile> builder)
    {
        builder.ToTable("case_evidence_files");
        builder.HasKey(static f => new { f.CaseFileId, f.StorageKey });
        builder.Property(static f => f.StorageKey).HasMaxLength(StoredFile.StorageKeyMaxLength);
        builder.Property(static f => f.Sha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static f => f.DocumentId).HasComment("documents.id, no foreign key: the row goes with the case, not with the document");
    }
}
