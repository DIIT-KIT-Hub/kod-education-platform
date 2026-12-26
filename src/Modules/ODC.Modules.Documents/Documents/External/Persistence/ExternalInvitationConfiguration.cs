using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;

namespace ODC.Modules.Documents.Documents.External.Persistence;

/// <summary>
/// Maps the invitations of people without an account, the evidence of who came and the marks of the reminders.
/// </summary>
internal sealed class ExternalInvitationConfiguration : IEntityTypeConfiguration<ExternalInvitation>, IEntityTypeConfiguration<ExternalProof>, IEntityTypeConfiguration<ExternalDeadlineNotice>
{
    /// <summary>
    /// The unique index of the hashes of the codes.
    /// </summary>
    public const string CodeIndex = "ix_external_invitations_code_hash";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ExternalInvitation> builder)
    {
        builder.ToTable("external_invitations", static table =>
        {
            table.HasCheckConstraint("ck_external_invitations_letters_of_day", "letters_of_day >= 1");
            table.HasCheckConstraint("ck_external_invitations_failed_proofs", "failed_proofs >= 0");
            table.HasCheckConstraint("ck_external_invitations_ended_at", "(state IN ('Pending', 'Identified')) = (ended_at IS NULL)");
        });
        builder.Property(static i => i.CodeHash).HasMaxLength(ExternalInvitation.HashLength);
        builder.Property(static i => i.PendingCode).HasMaxLength(ExternalInvitation.ProtectedCodeMaxLength);
        builder.Property(static i => i.CertificateIssuer).HasMaxLength(ExternalInvitation.IssuerMaxLength);
        builder.Property(static i => i.CertificateSerialNumber).HasMaxLength(ExternalInvitation.SerialNumberMaxLength);
        builder.Property(static i => i.InvitedSignerId).HasComment("A step of the document's route (no foreign key: the invitation outlives the step).");
        builder.Property(static i => i.InvitedById).HasComment("The document's author (no foreign key: the document has one).");
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasOne<Document>().WithMany().HasForeignKey(static i => i.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(static i => i.CodeHash, CodeIndex).IsUnique().HasDatabaseName(CodeIndex);
        builder.HasIndex(static i => new { i.InvitedSignerId, i.SentAt }).IsUnique();
        builder.HasIndex(static i => i.LetterDay);
        builder.HasIndex(static i => i.ExpiresAt).HasFilter("state IN ('Pending', 'Identified')").HasDatabaseName("ix_external_invitations_expires_at_live");
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ExternalProof> builder)
    {
        builder.ToTable("external_proofs");
        builder.Property(static p => p.CertificateIssuer).HasMaxLength(ExternalInvitation.IssuerMaxLength);
        builder.Property(static p => p.CertificateSerialNumber).HasMaxLength(ExternalInvitation.SerialNumberMaxLength);
        builder.Property(static p => p.InvitationId).HasComment("An invitation (no foreign key: the evidence outlives it).");
        builder.Property(static p => p.DocumentId).HasComment("A document (no foreign key: the evidence outlives it).");
        builder.HasIndex(static p => p.InvitationId);
        builder.HasIndex(static p => p.StatementHash, ExternalProof.StatementHashIndex).IsUnique().HasDatabaseName(ExternalProof.StatementHashIndex);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ExternalDeadlineNotice> builder)
    {
        builder.ToTable("external_deadline_notices");

        // The claim of a reminder: the second server of a race is refused by it.
        builder.HasIndex(static n => new { n.InvitedSignerId, n.Day }).IsUnique();
        builder.HasOne<InvitedSigner>().WithMany().HasForeignKey(static n => n.InvitedSignerId).OnDelete(DeleteBehavior.Cascade);
    }
}
