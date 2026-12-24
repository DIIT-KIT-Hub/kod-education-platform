using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Deadlines.Persistence;

/// <summary>
/// Maps the changes of deadlines and the marks of the reminders.
/// </summary>
internal sealed class DeadlineConfiguration : IEntityTypeConfiguration<DocumentDeadlineChange>, IEntityTypeConfiguration<DocumentDeadlineNotice>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentDeadlineChange> builder)
    {
        builder.ToTable("document_deadline_changes", static table => table.HasCheckConstraint("ck_document_deadline_changes_stage", "stage >= 1"));
        builder.Property(static c => c.Reason).HasMaxLength(DocumentDeadlineChange.ReasonMaxLength);

        // The history of a document.
        builder.HasIndex(static c => new { c.DocumentId, c.ChangedAt });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static c => c.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static c => c.User)
            .WithMany()
            .HasForeignKey(static c => c.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentDeadlineNotice> builder)
    {
        builder.ToTable("document_deadline_notices");

        // The claim of a reminder: the second server of a race is refused by it.
        builder.HasIndex(static n => new { n.SignerId, n.DueAt, n.Day }).IsUnique();

        builder.HasOne<DocumentSigner>()
            .WithMany()
            .HasForeignKey(static n => n.SignerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
