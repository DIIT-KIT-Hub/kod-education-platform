using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Templates.Domain;

namespace ODC.Modules.Documents.Templates.Persistence;

/// <summary>
/// Maps the templates of documents.
/// </summary>
internal sealed class DocumentTemplateConfiguration : IEntityTypeConfiguration<DocumentTemplate>
{
    /// <summary>
    /// The unique index of the names.
    /// </summary>
    public const string NameIndex = "ix_document_templates_name";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentTemplate> builder)
    {
        builder.ToTable("document_templates", static table =>
        {
            table.HasCheckConstraint("ck_document_templates_name", "btrim(name::text) <> ''");
            table.HasCheckConstraint("ck_document_templates_placeholders", "jsonb_typeof(placeholders) = 'array'");
        });
        builder.Property(static t => t.Name).HasMaxLength(DocumentTemplate.NameMaxLength).HasColumnType("citext");
        builder.Property(static t => t.Placeholders).HasJsonList();

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.ComplexProperty(static t => t.File, static file =>
        {
            file.Property(static f => f.FileName).HasColumnName("file_name").HasMaxLength(StoredFile.FileNameMaxLength);
            file.Property(static f => f.ContentType).HasColumnName("file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
            file.Property(static f => f.Size).HasColumnName("file_size");
            file.Property(static f => f.Sha256).HasColumnName("file_sha256").HasMaxLength(64).IsFixedLength();
            file.Property(static f => f.StorageKey).HasColumnName("file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
            file.Ignore(static f => f.IsPdf);
        });

        builder.HasIndex(static t => t.Name).IsUnique().HasDatabaseName(NameIndex);
        builder.HasIndex(static t => t.DocumentTypeId);

        builder.HasOne(static t => t.DocumentType)
            .WithMany()
            .HasForeignKey(static t => t.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static t => t.UploadedBy)
            .WithMany()
            .HasForeignKey(static t => t.UploadedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
