using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Signing.Persistence;

/// <summary>
/// Maps the files signed with the file signing tool (<c>signed_files</c>, <c>signed_file_originals</c>) and the space
/// saves under way hold (<c>signed_file_reservations</c>).
/// </summary>
internal sealed class SignedFileConfiguration
    : IEntityTypeConfiguration<SignedFile>, IEntityTypeConfiguration<SignedFileOriginal>, IEntityTypeConfiguration<SignedFileReservation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SignedFileReservation> builder)
    {
        builder.ToTable("signed_file_reservations");
        builder.HasIndex(static r => r.OwnerId);
        builder.HasIndex(static r => r.ExpiresAt);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static r => r.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SignedFile> builder)
    {
        builder.ToTable("signed_files");
        builder.Property(static f => f.Title).HasMaxLength(SignedFile.TitleMaxLength).HasColumnType("citext");
        builder.Property(static f => f.Level).HasMaxLength(DocumentSignature.LevelMaxLength);
        builder.Property(static f => f.Unverified).HasMaxLength(SignedFile.ReasonMaxLength);

        // The quotas sum the sizes (SignedFileQuota, review R4-Q07): the index carries them, so the person's sum reads
        // only their entries of it and the organization's one an index-only scan of this narrow index, never the rows.
        builder.HasIndex(static f => new { f.OwnerId, f.CreatedAt }).IncludeProperties(static f => f.TotalSize);
        builder.HasIndex(static f => f.RemoveAfter).HasFilter("remove_after IS NOT NULL");

        builder.ComplexProperty(static f => f.Signature, static file =>
        {
            file.Property(static x => x.FileName).HasColumnName("file_name").HasMaxLength(StoredFile.FileNameMaxLength);
            file.Property(static x => x.ContentType).HasColumnName("file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
            file.Property(static x => x.Size).HasColumnName("file_size");
            file.Property(static x => x.Sha256).HasColumnName("file_sha256").HasMaxLength(64).IsFixedLength();
            file.Property(static x => x.StorageKey).HasColumnName("file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
            file.Ignore(static x => x.IsPdf);
        });
        builder.ComplexProperty(static f => f.Certificate, static c =>
        {
            c.Property(static x => x.SubjectFullName).HasColumnName("cert_subject").HasMaxLength(256);
            c.Property(static x => x.SubjectOrganization).HasColumnName("cert_organization").HasMaxLength(256);
            c.Property(static x => x.SubjectTaxId).HasColumnName("cert_tax_id").HasMaxLength(32);
            c.Property(static x => x.IssuerName).HasColumnName("cert_issuer").HasMaxLength(256);
            c.Property(static x => x.SerialNumber).HasColumnName("cert_serial").HasMaxLength(128);
            c.Property(static x => x.ValidFrom).HasColumnName("cert_valid_from");
            c.Property(static x => x.ValidTo).HasColumnName("cert_valid_to");
        });

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static f => f.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static f => f.Originals)
            .WithOne()
            .HasForeignKey(static o => o.SignedFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(static f => f.Originals).HasField("_originals").UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SignedFileOriginal> builder)
    {
        builder.ToTable("signed_file_originals");
        builder.HasIndex(static o => o.SignedFileId);
        builder.ComplexProperty(static o => o.File, static file =>
        {
            file.Property(static x => x.FileName).HasColumnName("file_name").HasMaxLength(StoredFile.FileNameMaxLength);
            file.Property(static x => x.ContentType).HasColumnName("file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
            file.Property(static x => x.Size).HasColumnName("file_size");
            file.Property(static x => x.Sha256).HasColumnName("file_sha256").HasMaxLength(64).IsFixedLength();
            file.Property(static x => x.StorageKey).HasColumnName("file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
            file.Ignore(static x => x.IsPdf);
        });
    }
}
