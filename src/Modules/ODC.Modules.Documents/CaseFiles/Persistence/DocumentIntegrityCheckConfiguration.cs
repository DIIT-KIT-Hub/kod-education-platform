using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Persistence;

/// <summary>
/// Maps the checks of the stored files.
/// </summary>
internal sealed class DocumentIntegrityCheckConfiguration : IEntityTypeConfiguration<DocumentIntegrityCheck>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentIntegrityCheck> builder)
    {
        builder.ToTable("document_integrity_checks", static table =>
            table.HasCheckConstraint("ck_document_integrity_checks_failure_pair", "(failure IS NULL) = (failed_at IS NULL)"));
        builder.HasKey(static c => c.DocumentId);
        builder.Property(static c => c.DocumentId).ValueGeneratedNever();
        builder.HasIndex(static c => c.CheckedAt);
        builder.HasIndex(static c => c.VerifiableUntil);
        builder.HasIndex(static c => c.FailedAt).HasFilter("failure IS NOT NULL");
        builder.HasOne<Document>().WithOne().HasForeignKey<DocumentIntegrityCheck>(static c => c.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(static c => c.AcknowledgedBy).WithMany().HasForeignKey(static c => c.AcknowledgedById).OnDelete(DeleteBehavior.Restrict);
    }
}
