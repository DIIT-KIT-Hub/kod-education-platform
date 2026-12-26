using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Maps how far the walks through the stored files have come (<c>storage_sweeps</c>, the same table in the master database —
/// images and the platform's files — and in every organization's).
/// </summary>
internal sealed class StorageSweepCursorConfiguration : IEntityTypeConfiguration<StorageSweepCursor>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StorageSweepCursor> builder)
    {
        builder.ToTable("storage_sweeps");
        builder.HasKey(static c => c.Kind);
        builder.Property(static c => c.Kind).HasMaxLength(StorageSweepCursor.KindMaxLength);
        builder.Property(static c => c.LastKey).HasMaxLength(StorageSweepCursor.LastKeyMaxLength).IsRequired();
    }
}
