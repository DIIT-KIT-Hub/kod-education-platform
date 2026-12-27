using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="MaintenanceWindow"/> (<c>maintenance_windows</c> of the master; ADR 0011).
/// </summary>
internal sealed class MaintenanceWindowConfiguration : IEntityTypeConfiguration<MaintenanceWindow>
{
    /// <summary>
    /// The unique index that lets one window be open at a time.
    /// </summary>
    public const string OpenIndex = "ix_maintenance_windows_open";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MaintenanceWindow> builder)
    {
        builder.ToTable("maintenance_windows", static table =>
        {
            table.HasCheckConstraint("ck_maintenance_windows_times", "ends_at > starts_at AND announced_from <= starts_at");
            table.HasCheckConstraint("ck_maintenance_windows_ended", "is_open = (ended_at IS NULL) AND is_open = (outcome IS NULL)");
        });
        builder.Property(static w => w.Mode).HasConversion<string>().HasMaxLength(16);
        builder.Property(static w => w.Outcome).HasConversion<string>().HasMaxLength(16);
        builder.Property(static w => w.MessageUk).HasMaxLength(MaintenanceWindow.MessageMaxLength);
        builder.Property(static w => w.MessageEn).HasMaxLength(MaintenanceWindow.MessageMaxLength);
        builder.Property(static w => w.CreatedById).HasComment("users.id; no foreign key: the row outlives the account. Null: the operator's command");
        builder.Property(static w => w.EndedById).HasComment("users.id; no foreign key: the row outlives the account. Null: the operator's command or the clock");

        // PostgreSQL "xmin": two administrators (or one and the background work) changing the window at once cannot both win.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static w => new { w.StartsAt, w.Id });
        builder.HasIndex(static w => w.IsOpen, OpenIndex)
            .HasDatabaseName(OpenIndex)
            .IsUnique()
            .HasFilter("is_open");
    }
}
