using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.SavedRoutes.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Persistence;

/// <summary>
/// Maps the document types and their counters.
/// </summary>
internal sealed class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>, IEntityTypeConfiguration<DocumentTypeCounter>
{
    /// <summary>
    /// The unique index of the codes.
    /// </summary>
    public const string CodeIndex = "ix_document_types_code";

    /// <summary>
    /// The unique index of the names.
    /// </summary>
    public const string NameIndex = "ix_document_types_name";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentType> builder)
    {
        // The migration writes the built-in rows; what the organization sets on them (the description, the numbering, the
        // route, the fields, whether they are offered) lives in the same rows, so a later migration never writes them again.
        builder.ToTable("document_types", static table =>
        {
            table.HasCheckConstraint("ck_document_types_code", "code ~ '^[A-Za-z0-9_-]+$'");
            table.HasCheckConstraint("ck_document_types_name", "btrim(name::text) <> ''");
            table.HasCheckConstraint("ck_document_types_number_template", "position('{n}' in number_template) > 0");
            table.HasCheckConstraint("ck_document_types_fields", "jsonb_typeof(fields) = 'array'");
            table.HasCheckConstraint("ck_document_types_letterhead", "(letterhead_id IS NULL) = (letterhead_requisites IS NULL)");
            table.HasCheckConstraint("ck_document_types_signs", "jsonb_typeof(signs) = 'array'");
        });
        builder.Property(static t => t.Code).HasMaxLength(DocumentType.CodeMaxLength).HasColumnType("citext");
        builder.Property(static t => t.Name).HasMaxLength(DocumentType.NameMaxLength).HasColumnType("citext");
        builder.Property(static t => t.Description).HasMaxLength(DocumentType.DescriptionMaxLength);
        builder.Property(static t => t.NumberTemplate).HasMaxLength(NumberTemplates.MaxLength);
        builder.Property(static t => t.Fields).HasJsonList();
        builder.Property(static t => t.Signs).HasOptionalJsonList();
        builder.Property(static t => t.LetterheadRequisites).HasJsonRecord();
        builder.Property(static t => t.NumberedAt).HasDefaultValue(DocumentNumbering.OnCreation);
        builder.Property(static t => t.RequiresSignedResolutions).HasDefaultValue(false);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasIndex(static t => t.Code).IsUnique().HasDatabaseName(CodeIndex);
        builder.HasIndex(static t => t.Name).IsUnique().HasDatabaseName(NameIndex);

        builder.HasOne<SavedRoute>()
            .WithMany()
            .HasForeignKey(static t => t.DefaultRouteId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<RegistrationJournal>()
            .WithMany()
            .HasForeignKey(static t => t.JournalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Letterhead>()
            .WithMany()
            .HasForeignKey(static t => t.LetterheadId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(BuiltInDocumentTypes.All);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentTypeCounter> builder)
    {
        builder.ToTable("document_type_counters", static table => table.HasCheckConstraint("ck_document_type_counters_last_number", "last_number >= 0"));
        builder.HasKey(static c => new { c.TypeId, c.Year });
        builder.Property(static c => c.Year).ValueGeneratedNever();

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(static c => c.TypeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
