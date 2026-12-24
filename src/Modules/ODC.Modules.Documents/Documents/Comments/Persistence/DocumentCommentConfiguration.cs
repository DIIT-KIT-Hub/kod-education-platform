using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Comments.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Comments.Persistence;

/// <summary>
/// Maps the comments to documents.
/// </summary>
internal sealed class DocumentCommentConfiguration : IEntityTypeConfiguration<DocumentComment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentComment> builder)
    {
        builder.ToTable("document_comments", static table => table.HasCheckConstraint("ck_document_comments_body", "(body = '') = (deleted_at IS NOT NULL)"));

        // PostgreSQL "xmin": an edit and a deletion at the same moment cannot both win (409 concurrency).
        builder.Property<uint>("Version").IsRowVersion();
        builder.Property(static c => c.Body).HasMaxLength(DocumentComment.BodyMaxLength);

        // The list of a document's comments, the newest first.
        builder.HasIndex(static c => new { c.DocumentId, c.CreatedAt });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static c => c.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static c => c.Author)
            .WithMany()
            .HasForeignKey(static c => c.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
