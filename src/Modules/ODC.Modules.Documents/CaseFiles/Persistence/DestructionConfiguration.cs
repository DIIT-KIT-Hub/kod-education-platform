using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Persistence;

/// <summary>
/// Maps the acts of destruction and what is left of destroyed documents.
/// </summary>
internal sealed class DestructionConfiguration :
    IEntityTypeConfiguration<DestructionAct>,
    IEntityTypeConfiguration<DestructionActCase>,
    IEntityTypeConfiguration<DestroyedDocument>,
    IEntityTypeConfiguration<DestroyedDocumentLink>,
    IEntityTypeConfiguration<DestroyedFile>
{
    /// <summary>
    /// The unique index of the numbers of the acts.
    /// </summary>
    public const string NumberIndex = "ix_destruction_acts_year_number";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DestructionAct> builder)
    {
        builder.ToTable("destruction_acts", static table =>
        {
            // The rule of three people is the database's too: a program that forgets it cannot approve or carry out an act.
            table.HasCheckConstraint("ck_destruction_acts_people", "expert_id <> prepared_by_id AND head_id <> prepared_by_id AND expert_id <> head_id");
            table.HasCheckConstraint(
                "ck_destruction_acts_approved",
                "state NOT IN ('Approved', 'Executing', 'Executed') OR (expert_id IS NOT NULL AND head_id IS NOT NULL AND approved_at IS NOT NULL)");
            table.HasCheckConstraint("ck_destruction_acts_number", "number >= 1");
        });
        builder.Property(static a => a.Note).HasMaxLength(DestructionAct.NoteMaxLength);
        builder.Property(static a => a.RefusalReason).HasMaxLength(DestructionAct.NoteMaxLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static a => new { a.Year, a.Number }).IsUnique().HasDatabaseName(NumberIndex);
        builder.HasIndex(static a => a.State);

        builder.HasOne(static a => a.PreparedBy).WithMany().HasForeignKey(static a => a.PreparedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static a => a.Expert).WithMany().HasForeignKey(static a => a.ExpertId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static a => a.Head).WithMany().HasForeignKey(static a => a.HeadId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static a => a.EndedBy).WithMany().HasForeignKey(static a => a.EndedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static a => a.ExecutedBy).WithMany().HasForeignKey(static a => a.ExecutedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(static a => a.Cases).WithOne().HasForeignKey(static c => c.ActId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DestructionActCase> builder)
    {
        builder.ToTable("destruction_act_cases");
        builder.Property(static c => c.Index).HasMaxLength(CaseFile.IndexMaxLength);
        builder.Property(static c => c.Title).HasMaxLength(CaseFile.TitleMaxLength);
        builder.Property(static c => c.ScheduleReference).HasMaxLength(CaseFile.ScheduleReferenceMaxLength);
        builder.HasIndex(static c => new { c.ActId, c.CaseFileId }).IsUnique();
        builder.HasOne<CaseFile>().WithMany().HasForeignKey(static c => c.CaseFileId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DestroyedDocument> builder)
    {
        builder.ToTable("destroyed_documents");

        // The identifier is the one the document had, never generated.
        builder.Property(static d => d.Id).ValueGeneratedNever();
        builder.Property(static d => d.RegistrationNumber).HasMaxLength(Document.RegistrationNumberMaxLength);
        builder.Property(static d => d.Title).HasMaxLength(Document.TitleMaxLength);
        builder.Property(static d => d.TypeName).HasMaxLength(DestroyedDocument.TypeNameMaxLength);
        builder.Property(static d => d.FileSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static d => d.OrganizationUnitId).HasComment("organization_units.id, no foreign key: the record outlives the unit");
        builder.Property(static d => d.PackageId).HasComment("the main document or its record, no foreign key");
        builder.HasIndex(static d => d.RegistrationNumber).IsUnique();
        builder.HasIndex(static d => d.CaseFileId);
        builder.HasOne<CaseFile>().WithMany().HasForeignKey(static d => d.CaseFileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DestructionAct>().WithMany().HasForeignKey(static d => d.ActId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DestroyedDocumentLink> builder)
    {
        builder.ToTable("destroyed_document_links");
        builder.HasIndex(static l => l.DocumentId);
        builder.HasOne<Document>().WithMany().HasForeignKey(static l => l.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<DestroyedDocument>().WithMany().HasForeignKey(static l => l.DestroyedDocumentId).OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DestroyedFile> builder)
    {
        builder.ToTable("destroyed_files");
        builder.Property(static f => f.StorageKey).HasMaxLength(StoredFile.StorageKeyMaxLength);
        builder.HasIndex(static f => f.StorageKey).IsUnique();
        builder.HasIndex(static f => new { f.ActId, f.CaseFileId });
        builder.HasOne<DestructionAct>().WithMany().HasForeignKey(static f => f.ActId).OnDelete(DeleteBehavior.Restrict);
    }
}
