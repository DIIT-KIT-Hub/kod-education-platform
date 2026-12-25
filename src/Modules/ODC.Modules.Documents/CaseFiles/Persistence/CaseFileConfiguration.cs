using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Persistence;

/// <summary>
/// Maps the cases and the legal holds.
/// </summary>
internal sealed class CaseFileConfiguration : IEntityTypeConfiguration<CaseFile>, IEntityTypeConfiguration<LegalHold>
{
    /// <summary>
    /// The unique index of the cases: one index per year.
    /// </summary>
    public const string IndexIndex = "ix_case_files_year_index";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CaseFile> builder)
    {
        builder.ToTable("case_files", static table =>
        {
            table.HasCheckConstraint("ck_case_files_year", $"year BETWEEN {CaseFile.EarliestYear} AND {CaseFile.LatestYear}");
            table.HasCheckConstraint(
                "ck_case_files_retention",
                $"(retention_kind = 'Years') = (retention_years IS NOT NULL) AND retention_years BETWEEN 1 AND {CaseRetention.MaxYears}");

            // A permanent case never has the end of a period, so no comparison ever finds it expired; and none is destroyed.
            table.HasCheckConstraint(
                "ck_case_files_permanent",
                "retention_kind <> 'Permanent' OR (retain_until IS NULL AND destruction_act_id IS NULL AND state NOT IN ('Destroying', 'Destroyed'))");
            table.HasCheckConstraint("ck_case_files_closed", "(state = 'Open') = (closed_at IS NULL)");
            table.HasCheckConstraint("ck_case_files_act", "state NOT IN ('Destroying', 'Destroyed') OR destruction_act_id IS NOT NULL");
            table.HasCheckConstraint("ck_case_files_document_count", "document_count >= 0");
        });
        builder.Property(static c => c.Index).HasMaxLength(CaseFile.IndexMaxLength).HasColumnType("citext");
        builder.Property(static c => c.Title).HasMaxLength(CaseFile.TitleMaxLength);
        builder.Property(static c => c.ScheduleReference).HasMaxLength(CaseFile.ScheduleReferenceMaxLength);
        builder.Property(static c => c.Notes).HasMaxLength(CaseFile.NotesMaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token: filing, closing, holding and destroying a case
        // at the same moment exclude each other.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static c => new { c.Year, c.Index }).IsUnique().HasDatabaseName(IndexIndex);
        builder.HasIndex(static c => new { c.State, c.RetainUntil });
        builder.HasIndex(static c => c.OrganizationUnitId);
        builder.HasIndex(static c => c.DestructionActId);

        builder.HasOne(static c => c.OrganizationUnit).WithMany().HasForeignKey(static c => c.OrganizationUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static c => c.ClosedBy).WithMany().HasForeignKey(static c => c.ClosedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static c => c.TransferredBy).WithMany().HasForeignKey(static c => c.TransferredById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DestructionAct>().WithMany().HasForeignKey(static c => c.DestructionActId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LegalHold> builder)
    {
        builder.ToTable("legal_holds", static table =>
        {
            table.HasCheckConstraint("ck_legal_holds_target", "(case_file_id IS NULL) <> (document_id IS NULL)");
            table.HasCheckConstraint("ck_legal_holds_lifted", "(lifted_at IS NULL) = (lifted_by_id IS NULL)");
        });
        builder.Property(static h => h.Reason).HasMaxLength(LegalHold.ReasonMaxLength);
        builder.HasIndex(static h => h.CaseFileId);
        builder.HasIndex(static h => h.DocumentId);

        // Restrict: PostgreSQL itself refuses to delete a document while a row of a hold names it.
        builder.HasOne<CaseFile>().WithMany().HasForeignKey(static h => h.CaseFileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Document>().WithMany().HasForeignKey(static h => h.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static h => h.PlacedBy).WithMany().HasForeignKey(static h => h.PlacedById).OnDelete(DeleteBehavior.Restrict);
    }
}
