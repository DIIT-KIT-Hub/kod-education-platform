using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Links.Persistence;

/// <summary>
/// Maps the links between documents.
/// </summary>
internal sealed class DocumentLinkConfiguration : IEntityTypeConfiguration<DocumentLink>
{
    /// <summary>
    /// The unique index: two documents are linked once in the same way.
    /// </summary>
    public const string UniqueIndex = "ix_document_links_from_id_to_id_kind";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentLink> builder)
    {
        builder.ToTable("document_links", static table => table.HasCheckConstraint("ck_document_links_self", "from_id <> to_id"));
        builder.HasIndex(static l => new { l.FromId, l.ToId, l.Kind }).IsUnique().HasDatabaseName(UniqueIndex);
        builder.HasIndex(static l => l.ToId);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static l => l.FromId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static l => l.ToId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
