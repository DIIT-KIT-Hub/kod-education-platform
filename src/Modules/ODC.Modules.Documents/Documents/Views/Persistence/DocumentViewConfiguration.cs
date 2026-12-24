using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Views.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Documents.Views.Persistence;

/// <summary>
/// Maps who opened the documents.
/// </summary>
internal sealed class DocumentViewConfiguration : IEntityTypeConfiguration<DocumentView>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentView> builder)
    {
        builder.ToTable("document_views", static table => table.HasCheckConstraint("ck_document_views_counts", "view_count >= 0 AND download_count >= 0"));

        // The key is what the list of a document reads and what the upsert conflicts on.
        builder.HasKey(static v => new { v.DocumentId, v.MemberId });

        // Rewritten at every opening, and no index holds the changed columns.
        ModelRules.UpdatedInPlace(builder);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static v => v.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static v => v.MemberId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
