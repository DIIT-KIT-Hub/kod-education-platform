using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the exports and imports done in the background (<c>background_jobs</c> of every organization's database).
/// </summary>
internal sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJob>
{
    /// <summary>
    /// The index that lets one job of a lane run at a time: an organization with a long queue takes one worker's place of each
    /// lane, never all of them.
    /// </summary>
    public const string RunningIndex = "ix_background_jobs_running";

    /// <summary>
    /// The index that keeps a repeated request from ordering twice.
    /// </summary>
    public const string RequestIndex = "ix_background_jobs_request";

    /// <summary>
    /// The index of the due jobs.
    /// </summary>
    private const string DueIndex = "ix_background_jobs_due";

    /// <summary>
    /// The index of what is to expire.
    /// </summary>
    private const string ExpiryIndex = "ix_background_jobs_expiry";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BackgroundJob> builder)
    {
        builder.ToTable("background_jobs", static table =>
        {
            table.HasCheckConstraint("ck_background_jobs_lanes", "(direction = 'Import') = (lane = 'Imports')");
            table.HasCheckConstraint("ck_background_jobs_lease", "(state = 'Running') = (lease_token IS NOT NULL) AND (lease_token IS NULL) = (leased_until IS NULL)");
            table.HasCheckConstraint("ck_background_jobs_source", "source_storage_key IS NULL OR (direction = 'Import' AND source_name IS NOT NULL AND source_size IS NOT NULL AND source_sha256 IS NOT NULL)");
            table.HasCheckConstraint("ck_background_jobs_result", "result_storage_key IS NULL OR (direction = 'Export' AND result_name IS NOT NULL AND result_type IS NOT NULL AND result_size IS NOT NULL)");
            table.HasCheckConstraint("ck_background_jobs_confirmation", "direction = 'Import' OR (confirmed_at IS NULL AND confirmation_seal IS NULL AND state <> 'AwaitingConfirmation')");
        });
        ModelRules.AsQueue(builder);
        builder.HasKey(static j => j.Id);
        builder.Property(static j => j.Kind).HasMaxLength(BackgroundJob.KindMaxLength);
        builder.Property(static j => j.Format).HasMaxLength(BackgroundJob.FormatMaxLength);
        builder.Property(static j => j.Language).HasMaxLength(BackgroundJob.LanguageMaxLength);
        builder.Property(static j => j.SourceStorageKey).HasMaxLength(BackgroundJob.StorageKeyMaxLength);
        builder.Property(static j => j.SourceName).HasMaxLength(BackgroundJob.FileNameMaxLength);
        builder.Property(static j => j.SourceSha256).HasMaxLength(BackgroundJob.DigestLength);
        builder.Property(static j => j.ResultStorageKey).HasMaxLength(BackgroundJob.StorageKeyMaxLength);
        builder.Property(static j => j.ResultName).HasMaxLength(BackgroundJob.FileNameMaxLength);
        builder.Property(static j => j.ResultType).HasMaxLength(BackgroundJob.MediaTypeMaxLength);
        builder.Property(static j => j.Error).HasMaxLength(BackgroundJob.ErrorMaxLength);
        builder.Property(static j => j.Parameters).HasComment("Encrypted with Data Protection; empty once the job ended");
        builder.Property(static j => j.Report).HasComment("Encrypted with Data Protection: it names people");
        builder.Property(static j => j.OrderSeal).HasComment("Who ordered what, sealed with Data Protection: the row alone runs nothing");
        builder.Property(static j => j.RequestSeal).HasComment("What the request with this key asked for: a digest sealed with Data Protection");
        builder.Ignore(static j => j.IsApplying);
        builder.Ignore(static j => j.IsUnfinished);

        // PostgreSQL "xmin": its owner and the worker changing one job at once cannot both win.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasOne<Member>().WithMany().HasForeignKey(static j => j.RequestedById).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(static j => new { j.RequestedById, j.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(static j => new { j.RequestedById, j.RequestKey }, RequestIndex)
            .HasDatabaseName(RequestIndex)
            .IsUnique()
            .HasFilter("request_key IS NOT NULL");
        builder.HasIndex(static j => j.Lane, RunningIndex)
            .HasDatabaseName(RunningIndex)
            .IsUnique()
            .HasFilter("state = 'Running'");
        builder.HasIndex(static j => new { j.Lane, j.NextAttemptAt, j.Id }, DueIndex)
            .HasDatabaseName(DueIndex)
            .HasFilter("state = 'Queued'");
        builder.HasIndex(static j => j.ExpiresAt, ExpiryIndex)
            .HasDatabaseName(ExpiryIndex)
            .HasFilter("expires_at IS NOT NULL");
    }
}
