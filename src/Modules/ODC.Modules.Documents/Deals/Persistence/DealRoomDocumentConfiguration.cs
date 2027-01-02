using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Deals.Persistence;

/// <summary>
/// Maps the documents of the deal rooms.
/// </summary>
internal sealed class DealRoomDocumentConfiguration : IEntityTypeConfiguration<DealRoomDocument>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DealRoomDocument> builder)
    {
        builder.ToTable("deal_room_documents");
        builder.HasKey(static d => new { d.RoomId, d.DocumentId });
        builder.HasIndex(static d => d.DocumentId);

        builder.HasOne<DealRoom>()
            .WithMany()
            .HasForeignKey(static d => d.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        // A deleted or destroyed document leaves its rooms with its row.
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static d => d.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static d => d.AddedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
