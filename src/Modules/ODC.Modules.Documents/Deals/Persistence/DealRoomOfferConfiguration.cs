using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Deals.Persistence;

/// <summary>
/// Maps the files offered in deal rooms.
/// </summary>
internal sealed class DealRoomOfferConfiguration : IEntityTypeConfiguration<DealRoomOffer>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DealRoomOffer> builder)
    {
        builder.ToTable("deal_room_offers", static table => table.HasCheckConstraint("ck_deal_room_offers_file", "(state = 'Pending') = (storage_key IS NOT NULL)"));
        builder.Property(static o => o.FileName).HasMaxLength(DealRoomEvent.SubjectMaxLength);
        builder.Property(static o => o.ContentType).HasMaxLength(StoredFile.ContentTypeMaxLength);
        builder.Property(static o => o.StorageKey).HasMaxLength(StoredFile.StorageKeyMaxLength);
        builder.Property(static o => o.Sha256).HasMaxLength(64);
        builder.Property(static o => o.Reason).HasMaxLength(DealRoomOffer.ReasonMaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token: two decisions never both stand.
        builder.Property<uint>("Version").IsRowVersion();

        // The files of a room, and those whose time is over.
        builder.HasIndex(static o => new { o.RoomId, o.State });
        builder.HasIndex(static o => o.ExpiresAt).HasFilter("state = 'Pending'");

        // The quota of a person, and the sweep of the stored files.
        builder.HasIndex(static o => o.SubmittedById);
        builder.HasIndex(static o => o.StorageKey).IsUnique().HasFilter("storage_key IS NOT NULL");

        builder.HasOne<DealRoom>()
            .WithMany()
            .HasForeignKey(static o => o.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static o => o.SubmittedBy)
            .WithMany()
            .HasForeignKey(static o => o.SubmittedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static o => o.DecidedBy)
            .WithMany()
            .HasForeignKey(static o => o.DecidedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static o => o.DocumentId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
