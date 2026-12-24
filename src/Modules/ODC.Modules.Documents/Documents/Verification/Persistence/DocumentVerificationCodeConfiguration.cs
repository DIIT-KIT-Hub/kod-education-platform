using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Verification.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Documents.Verification.Persistence;

/// <summary>
/// Maps the public verification codes of the documents.
/// </summary>
internal sealed class DocumentVerificationCodeConfiguration : IEntityTypeConfiguration<DocumentVerificationCode>
{
    /// <summary>
    /// The unique index that leaves a document one code in force.
    /// </summary>
    public const string OneInForceIndex = "ix_document_verification_codes_document_id_in_force";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentVerificationCode> builder)
    {
        builder.ToTable("document_verification_codes", static table => table.HasCheckConstraint("ck_document_verification_codes_revoked", "(revoked_at IS NULL) = (revoked_by_id IS NULL)"));

        // PostgreSQL "xmin": two revocations at the same moment cannot both win (409 concurrency).
        builder.Property<uint>("Version").IsRowVersion();
        builder.Property(static c => c.CodeHash).HasMaxLength(DocumentVerificationCode.CodeHashLength).IsFixedLength();
        builder.Property(static c => c.EncryptedCode).HasMaxLength(DocumentVerificationCode.EncryptedCodeMaxLength);

        // What the public address is looked up by.
        builder.HasIndex(static c => c.CodeHash).IsUnique();

        // Two people who open a sheet at the same moment get one code: the second insertion loses and reads the first.
        builder.HasIndex(static c => c.DocumentId, OneInForceIndex)
            .IsUnique()
            .HasFilter("revoked_at IS NULL")
            .HasDatabaseName(OneInForceIndex);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static c => c.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static c => c.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static c => c.RevokedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
