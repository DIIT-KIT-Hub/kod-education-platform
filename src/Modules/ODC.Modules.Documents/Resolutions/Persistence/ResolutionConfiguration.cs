using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Persistence;

/// <summary>
/// Maps the resolutions with their people, the documents their reports name, the changes of their last days and of their
/// control, the signatures of their authors and the marks of the reminders.
/// </summary>
internal sealed class ResolutionConfiguration :
    IEntityTypeConfiguration<Resolution>,
    IEntityTypeConfiguration<ResolutionAssignee>,
    IEntityTypeConfiguration<ResolutionAnswer>,
    IEntityTypeConfiguration<ResolutionDueChange>,
    IEntityTypeConfiguration<ResolutionControlChange>,
    IEntityTypeConfiguration<ResolutionSignature>,
    IEntityTypeConfiguration<ResolutionNotice>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Resolution> builder)
    {
        builder.ToTable("resolutions", static table =>
        {
            table.HasCheckConstraint("ck_resolutions_depth", "depth BETWEEN 1 AND 5 AND (depth = 1) = (parent_id IS NULL)");
            table.HasCheckConstraint("ck_resolutions_closed", "(state IN ('Active', 'Draft')) = (closed_at IS NULL)");
            table.HasCheckConstraint("ck_resolutions_draft", "state <> 'Draft' OR (requires_signature AND signed_wording IS NULL)");
            table.HasCheckConstraint("ck_resolutions_signed_wording", "signed_wording IS NULL OR signed_wording BETWEEN 0 AND wording");
        });
        builder.Property(static r => r.Text).HasMaxLength(Resolution.TextMaxLength);
        builder.Property(static r => r.CancelReason).HasMaxLength(Resolution.ReasonMaxLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(static r => r.Responsible);

        // The card of a document, and the resolutions under another one.
        builder.HasIndex(static r => r.DocumentId);
        builder.HasIndex(static r => r.ParentId);

        // The list of those a person wrote.
        builder.HasIndex(static r => new { r.AuthorId, r.State, r.DueOn });

        // The control board, and the reminders.
        builder.HasIndex(static r => new { r.State, r.DueOn });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static r => r.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Resolution>()
            .WithMany()
            .HasForeignKey(static r => r.ParentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static r => r.Author)
            .WithMany()
            .HasForeignKey(static r => r.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static r => r.Assignees)
            .WithOne(static a => a.Resolution)
            .HasForeignKey(static a => a.ResolutionId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ResolutionAssignee> builder)
    {
        builder.ToTable("resolution_assignees");
        builder.Property(static a => a.ReportText).HasMaxLength(ResolutionAssignee.ReportMaxLength);
        builder.Property(static a => a.ReturnReason).HasMaxLength(ResolutionAssignee.ReasonMaxLength);
        builder.HasIndex(static a => new { a.ResolutionId, a.UserId }).IsUnique();

        // The list of what is asked of a person, and the documents it opens to them.
        builder.HasIndex(static a => new { a.UserId, a.State, a.DueOn });

        // What a substitute reported stays theirs to see.
        builder.HasIndex(static a => a.ReportedById).HasFilter("reported_by_id IS NOT NULL");

        builder.HasOne(static a => a.User)
            .WithMany()
            .HasForeignKey(static a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static a => a.ReportedBy)
            .WithMany()
            .HasForeignKey(static a => a.ReportedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static a => a.DecidedBy)
            .WithMany()
            .HasForeignKey(static a => a.DecidedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static a => a.Answers)
            .WithOne()
            .HasForeignKey(static a => a.AssigneeId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ResolutionAnswer> builder)
    {
        builder.ToTable("resolution_answers");
        builder.HasIndex(static a => new { a.AssigneeId, a.DocumentId }).IsUnique();

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static a => a.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ResolutionDueChange> builder)
    {
        builder.ToTable("resolution_due_changes");
        builder.Property(static c => c.Reason).HasMaxLength(ResolutionDueChange.ReasonMaxLength);
        builder.HasIndex(static c => new { c.ResolutionId, c.ChangedAt });

        builder.HasOne<Resolution>()
            .WithMany()
            .HasForeignKey(static c => c.ResolutionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static c => c.User)
            .WithMany()
            .HasForeignKey(static c => c.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ResolutionControlChange> builder)
    {
        builder.ToTable("resolution_control_changes", static table => table.HasCheckConstraint("ck_resolution_control_changes_reason", "is_controlled OR reason IS NOT NULL"));
        builder.Property(static c => c.Reason).HasMaxLength(ResolutionControlChange.ReasonMaxLength);
        builder.HasIndex(static c => new { c.ResolutionId, c.ChangedAt });

        // What was taken off control in a period.
        builder.HasIndex(static c => c.ChangedAt).HasFilter("NOT is_controlled");

        builder.HasOne<Resolution>()
            .WithMany()
            .HasForeignKey(static c => c.ResolutionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static c => c.User)
            .WithMany()
            .HasForeignKey(static c => c.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ResolutionSignature> builder)
    {
        builder.ToTable("resolution_signatures");
        builder.Property(static s => s.CertificateIssuer).HasMaxLength(ResolutionSignature.IssuerMaxLength);
        builder.Property(static s => s.CertificateSerialNumber).HasMaxLength(ResolutionSignature.SerialNumberMaxLength);

        // One wording is signed once, whatever two servers do at a time.
        builder.HasIndex(static s => new { s.ResolutionId, s.Wording }).IsUnique();

        builder.HasOne<Resolution>()
            .WithMany()
            .HasForeignKey(static s => s.ResolutionId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ResolutionNotice> builder)
    {
        builder.ToTable("resolution_notices");

        // The claim of a reminder: the second server of a race is refused by it.
        builder.HasIndex(static n => new { n.AssigneeId, n.DueOn, n.Day }).IsUnique();

        builder.HasOne<ResolutionAssignee>()
            .WithMany()
            .HasForeignKey(static n => n.AssigneeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
