using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Documents.Import.Persistence;

/// <summary>
/// Maps the imports with their signatures and the reports about them.
/// </summary>
internal sealed class DocumentImportConfiguration : IEntityTypeConfiguration<DocumentImport>, IEntityTypeConfiguration<ImportedSignature>, IEntityTypeConfiguration<EuropeanReport>
{
    /// <summary>
    /// The unique index of the received files: one file is one document of the organization.
    /// </summary>
    public const string ContainerIndex = "ix_document_imports_container_sha256";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentImport> builder)
    {
        builder.ToTable("document_imports");

        // Two checks at once: the later one is refused, so the verdicts are those of one check.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static i => i.DocumentId).IsUnique();
        builder.HasIndex(static i => i.ImportedById);
        builder.ComplexProperty(static i => i.Container, static file =>
        {
            file.Property(static f => f.FileName).HasColumnName("file_name").HasMaxLength(StoredFile.FileNameMaxLength);
            file.Property(static f => f.ContentType).HasColumnName("file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
            file.Property(static f => f.Size).HasColumnName("file_size");
            file.Property(static f => f.Sha256).HasColumnName("file_sha256").HasMaxLength(64).IsFixedLength();
            file.Property(static f => f.StorageKey).HasColumnName("file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
            file.Ignore(static f => f.IsPdf);
        });
        builder.Property(static i => i.ContainerSha256).HasMaxLength(64).IsFixedLength();
        builder.HasIndex(static i => i.ContainerSha256).IsUnique().HasDatabaseName(ContainerIndex);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static i => i.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static i => i.ImportedBy)
            .WithMany()
            .HasForeignKey(static i => i.ImportedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static i => i.EuropeanReports)
            .WithOne()
            .HasForeignKey(static r => r.ImportId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static i => i.Signatures)
            .WithOne()
            .HasForeignKey(static s => s.ImportId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ImportedSignature> builder)
    {
        builder.ToTable("document_imported_signatures", static table =>
        {
            table.HasCheckConstraint("ck_document_imported_signatures_order", $"\"order\" BETWEEN 1 AND {DocumentImport.MaxSignatures}");

            // The full number of an outsider is never kept: only its last digits.
            table.HasCheckConstraint("ck_document_imported_signatures_tax_id", "cert_tax_id LIKE '******%' AND length(cert_tax_id) <= 10");

            // A conclusion stands only where the check was made.
            table.HasCheckConstraint("ck_document_imported_signatures_european", "(european_check IS NOT DISTINCT FROM 'Made') = (european_indication IS NOT NULL)");
        });
        builder.HasIndex(static s => new { s.ImportId, s.Order }).IsUnique();
        builder.Property(static s => s.Level).HasMaxLength(DocumentSignature.LevelMaxLength);
        builder.Property(static s => s.EuropeanIndication).HasMaxLength(EuropeanFindings.TextMaxLength);
        builder.Property(static s => s.EuropeanSubIndication).HasMaxLength(EuropeanFindings.TextMaxLength);
        builder.Property(static s => s.EuropeanQualification).HasMaxLength(EuropeanFindings.TextMaxLength);
        builder.Property(static s => s.EuropeanLevel).HasMaxLength(EuropeanFindings.TextMaxLength);
        builder.ComplexProperty(static s => s.Certificate, static c =>
        {
            c.Property(static x => x.SubjectFullName).HasColumnName("cert_subject").HasMaxLength(256);
            c.Property(static x => x.SubjectOrganization).HasColumnName("cert_organization").HasMaxLength(256);
            c.Property(static x => x.SubjectTaxId).HasColumnName("cert_tax_id").HasMaxLength(32);
            c.Property(static x => x.IssuerName).HasColumnName("cert_issuer").HasMaxLength(256);
            c.Property(static x => x.SerialNumber).HasColumnName("cert_serial").HasMaxLength(128);
            c.Property(static x => x.ValidFrom).HasColumnName("cert_valid_from");
            c.Property(static x => x.ValidTo).HasColumnName("cert_valid_to");
        });
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<EuropeanReport> builder)
    {
        builder.ToTable("document_import_reports");
        builder.HasIndex(static r => new { r.ImportId, r.Kind }).IsUnique();
        builder.ComplexProperty(static r => r.File, static file =>
        {
            file.Property(static f => f.FileName).HasColumnName("file_name").HasMaxLength(StoredFile.FileNameMaxLength);
            file.Property(static f => f.ContentType).HasColumnName("file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
            file.Property(static f => f.Size).HasColumnName("file_size");
            file.Property(static f => f.Sha256).HasColumnName("file_sha256").HasMaxLength(64).IsFixedLength();
            file.Property(static f => f.StorageKey).HasColumnName("file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
            file.Ignore(static f => f.IsPdf);
        });
    }
}
