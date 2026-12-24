using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="BackupRun"/> (<c>backup_runs</c> of the master).
/// </summary>
internal sealed class BackupRunConfiguration : IEntityTypeConfiguration<BackupRun>
{
    /// <summary>
    /// The unique index that lets one backup of an organization, or of the platform, wait at a time.
    /// </summary>
    public const string QueuedIndex = "ix_backup_runs_queued";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BackupRun> builder)
    {
        builder.ToTable("backup_runs");
        builder.Property(static r => r.OrganizationId).HasComment("organizations.id; no foreign key: the row outlives the organization. Null: the platform");
        builder.Property(static r => r.Code).HasMaxLength(OrganizationUnit.CodeMaxLength);
        builder.Property(static r => r.Trigger).HasConversion<string>().HasMaxLength(16);
        builder.Property(static r => r.RequestedById).HasComment("users.id; no foreign key: the row outlives the account");
        builder.Property(static r => r.Outcome).HasConversion<string>().HasMaxLength(16);
        builder.Property(static r => r.Folder).HasMaxLength(BackupRun.FolderMaxLength);
        builder.Property(static r => r.Problem).HasMaxLength(BackupRun.ProblemMaxLength);
        builder.HasIndex(static r => new { r.StartedAt, r.Id });
        builder.HasIndex(static r => new { r.OrganizationId, r.StartedAt });
        builder.HasIndex(static r => r.OrganizationId, QueuedIndex)
            .HasDatabaseName(QueuedIndex)
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("outcome = 'Queued'");
    }
}
