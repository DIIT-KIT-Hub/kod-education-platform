using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Persistence;

/// <summary>
/// Maps the people without an account on routes, and on the routes as they were sent.
/// </summary>
internal sealed class InvitedSignerConfiguration : IEntityTypeConfiguration<InvitedSigner>, IEntityTypeConfiguration<SentVersionInvited>
{
    /// <summary>
    /// Exactly one of the two says who signed or refused: a user, or a person without an account with a name of their own.
    /// </summary>
    public const string SignerCheck = "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InvitedSigner> builder)
    {
        builder.ToTable("document_invited_signers", static table =>
        {
            table.HasCheckConstraint("ck_document_invited_signers_stage", "stage >= 1");
            table.HasCheckConstraint("ck_document_invited_signers_days_limit", "days_limit BETWEEN 1 AND 365");
            table.HasCheckConstraint("ck_document_invited_signers_identity", "CASE WHEN european_identifier IS NULL THEN tax_number IS NOT NULL OR edrpou IS NOT NULL ELSE tax_number IS NULL AND edrpou IS NULL END");
            table.HasCheckConstraint("ck_document_invited_signers_european_identifier", "european_identifier ~ '^[A-Za-z0-9 ''()+,./:=?-]{2,64}$'");
            table.HasCheckConstraint("ck_document_invited_signers_tax_number", "tax_number ~ '^[0-9]{10}$'");
            table.HasCheckConstraint("ck_document_invited_signers_edrpou", "edrpou ~ '^[0-9]{8}$'");
        });
        builder.Property(static s => s.Name).HasMaxLength(Invitee.NameMaxLength);
        builder.Property(static s => s.Email).HasMaxLength(User.EmailMaxLength);
        builder.Property(static s => s.TaxNumber).HasMaxLength(TaxNumber.Length);
        builder.Property(static s => s.Edrpou).HasMaxLength(EdrpouCode.Length);
        builder.Property(static s => s.EuropeanIdentifier).HasMaxLength(EuropeanIdentifier.MaxLength);
        builder.Property(static s => s.Comment).HasMaxLength(DocumentSigner.CommentMaxLength);

        // Not unique: a new order of the route rewrites the kept rows one after another.
        builder.HasIndex(static s => new { s.DocumentId, s.Order });
        builder.HasIndex(static s => s.DueAt).HasFilter("status = 'Pending' AND due_at IS NOT NULL").HasDatabaseName("ix_document_invited_signers_due_at_pending");
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentVersionInvited> builder)
    {
        builder.ToTable("document_sent_version_invited", static table =>
        {
            table.HasCheckConstraint("ck_document_sent_version_invited_stage", "stage >= 1");
            table.HasCheckConstraint("ck_document_sent_version_invited_days_limit", "days_limit BETWEEN 1 AND 365");
        });
        builder.Property(static s => s.Name).HasMaxLength(Invitee.NameMaxLength);
        builder.Property(static s => s.Comment).HasMaxLength(DocumentSigner.CommentMaxLength);
        builder.Property(static s => s.InvitedSignerId).HasComment("A step of the document's route (no foreign key: the author may take the person off it meanwhile).");
        builder.HasIndex(static s => new { s.SentVersionId, s.Order }).IsUnique();
    }
}
