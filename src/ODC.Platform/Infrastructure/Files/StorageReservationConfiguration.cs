using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Maps the space uploads under way hold (<c>storage_reservations</c>, the same table in the master database — requests
/// to the support — and in every organization's: chats and documents).
/// </summary>
internal sealed class StorageReservationConfiguration : IEntityTypeConfiguration<StorageReservation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StorageReservation> builder)
    {
        builder.ToTable("storage_reservations", static table => table.HasCheckConstraint("ck_storage_reservations_size", "size > 0"));
        ModelRules.AsQueue(builder);
        builder.HasIndex(static r => new { r.Area, r.OwnerId });
        builder.HasIndex(static r => r.ExpiresAt);
        builder.Property(static r => r.OwnerId).HasComment("The person who uploads: a member (an organization's database) or an account (the master); no foreign key, the row lives for the upload only.");
    }
}
