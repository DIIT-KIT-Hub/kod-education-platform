using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Acquaintance.Persistence;

/// <summary>
/// Maps the rounds of acquaintance with what belongs to them. A document with a round is completed and never deleted, so
/// nothing here goes away with it.
/// </summary>
internal sealed class AcquaintanceConfiguration :
    IEntityTypeConfiguration<AcquaintanceRound>,
    IEntityTypeConfiguration<AcquaintanceSource>,
    IEntityTypeConfiguration<AcquaintanceEntry>,
    IEntityTypeConfiguration<AcquaintanceSignature>,
    IEntityTypeConfiguration<AcquaintanceNotice>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AcquaintanceRound> builder)
    {
        builder.ToTable("acquaintance_rounds", static table => table.HasCheckConstraint(
            "ck_acquaintance_rounds_closed",
            "(state = 'Closed') = (closed_at IS NOT NULL) AND (closed_at IS NULL) = (closed_by_id IS NULL)"));
        builder.Property(static r => r.Note).HasMaxLength(AcquaintanceRound.NoteMaxLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static r => new { r.DocumentId, r.StartedAt });

        // The rounds whose people may have to be reminded.
        builder.HasIndex(static r => r.DueAt).HasFilter("state = 'Open' AND completed_at IS NULL");

        builder.HasOne<Document>().WithMany().HasForeignKey(static r => r.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Member>().WithMany().HasForeignKey(static r => r.StartedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Member>().WithMany().HasForeignKey(static r => r.ClosedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(static r => r.Sources).WithOne().HasForeignKey(static s => s.RoundId).OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AcquaintanceSource> builder)
    {
        builder.ToTable("acquaintance_sources", static table => table.HasCheckConstraint(
            "ck_acquaintance_sources_role",
            "(kind = 'Position') = (role_id IS NOT NULL)"));
        builder.Property(static s => s.Name).HasMaxLength(AcquaintanceSource.NameMaxLength);
        builder.HasIndex(static s => s.RoundId);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AcquaintanceEntry> builder)
    {
        builder.ToTable("acquaintance_entries", static table => table.HasCheckConstraint(
            "ck_acquaintance_entries_acknowledged",
            "(state = 'Acknowledged') = (acknowledged_at IS NOT NULL) AND (acknowledged_at IS NULL) = (file_sha256 IS NULL)"));
        builder.Property(static e => e.UnitName).HasMaxLength(AcquaintanceEntry.PlaceMaxLength);
        builder.Property(static e => e.Position).HasMaxLength(AcquaintanceEntry.PlaceMaxLength);
        builder.Property(static e => e.FileSha256).HasMaxLength(AcquaintanceEntry.Sha256Length).IsFixedLength();

        // Nobody is in a round twice; the sheet by its states; what a person sees and is asked.
        builder.HasIndex(static e => new { e.RoundId, e.MemberId }).IsUnique();
        builder.HasIndex(static e => new { e.RoundId, e.State, e.MemberId });
        builder.HasIndex(static e => new { e.MemberId, e.DocumentId });
        builder.HasIndex(static e => e.DocumentId);

        builder.HasOne<AcquaintanceRound>().WithMany().HasForeignKey(static e => e.RoundId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Document>().WithMany().HasForeignKey(static e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static e => e.Member).WithMany().HasForeignKey(static e => e.MemberId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(static e => e.Signature).WithOne().HasForeignKey<AcquaintanceSignature>(static s => s.EntryId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AcquaintanceSignature> builder)
    {
        builder.ToTable("acquaintance_signatures");
        builder.Property(static s => s.CertificateIssuer).HasMaxLength(AcquaintanceSignature.IssuerMaxLength);
        builder.Property(static s => s.CertificateSerialNumber).HasMaxLength(AcquaintanceSignature.SerialNumberMaxLength);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AcquaintanceNotice> builder)
    {
        builder.ToTable("acquaintance_notices");

        // The claim of a reminder: the second one of a day is refused by it.
        builder.HasIndex(static n => new { n.RoundId, n.Day }).IsUnique();
        builder.HasOne<AcquaintanceRound>().WithMany().HasForeignKey(static n => n.RoundId).OnDelete(DeleteBehavior.Cascade);
    }
}
