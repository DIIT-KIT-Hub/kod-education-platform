using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;

/// <summary>
/// Maps the long-term copies and their time-stamps.
/// </summary>
internal sealed class LongTermCopyConfiguration : IEntityTypeConfiguration<LongTermCopy>, IEntityTypeConfiguration<LongTermCopyStamp>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LongTermCopy> builder)
    {
        builder.ToTable("long_term_copies", static table =>
        {
            table.HasCheckConstraint(
                "ck_long_term_copies_file",
                "num_nulls(storage_key, sha256, size, first_stamped_at, last_stamped_at, authority, authority_valid_until, renew_at) IN (0, 8)");
            table.HasCheckConstraint("ck_long_term_copies_previous", "num_nulls(previous_storage_key, previous_sha256, previous_size) IN (0, 3)");
            table.HasCheckConstraint("ck_long_term_copies_attempts", "num_nulls(failure, failed_at, next_attempt_at) IN (0, 3)");
            table.HasCheckConstraint("ck_long_term_copies_counts", "stamp_count >= 0 AND failed_attempts >= 0");
        });
        builder.HasKey(static c => c.Id);
        builder.Property(static c => c.Id).ValueGeneratedNever();
        builder.Property(static c => c.SourceSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static c => c.StorageKey).HasMaxLength(StoredFile.StorageKeyMaxLength);
        builder.Property(static c => c.Sha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static c => c.PreviousStorageKey).HasMaxLength(StoredFile.StorageKeyMaxLength);
        builder.Property(static c => c.PreviousSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static c => c.Authority).HasMaxLength(LongTermCopy.AuthorityMaxLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(static c => c.Current);
        builder.Ignore(static c => c.Previous);
        builder.HasIndex(static c => c.SignatureId).IsUnique();
        builder.HasIndex(static c => c.DocumentId);
        builder.HasIndex(static c => c.RenewAt);
        builder.HasOne<Document>().WithMany().HasForeignKey(static c => c.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<DocumentSignature>().WithMany().HasForeignKey(static c => c.SignatureId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany<LongTermCopyStamp>().WithOne().HasForeignKey(static s => s.CopyId).OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LongTermCopyStamp> builder)
    {
        builder.ToTable("long_term_copy_stamps", static table => table.HasCheckConstraint("ck_long_term_copy_stamps_number", "number > 0"));
        builder.HasKey(static s => new { s.CopyId, s.Number });
        builder.Property(static s => s.Number).ValueGeneratedNever();
        builder.Property(static s => s.Authority).HasMaxLength(LongTermCopy.AuthorityMaxLength);
        builder.Property(static s => s.AuthoritySerial).HasMaxLength(LongTermCopyStamp.AuthoritySerialMaxLength);
        builder.Property(static s => s.SourceSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static s => s.ResultSha256).HasMaxLength(64).IsFixedLength();
        builder.HasIndex(static s => s.StampedAt);
    }
}
