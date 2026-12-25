using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Answers "when was the last backup and is it good" for the administrator's pages and the readiness, by the records alone:
/// what the operator deleted or copied away since is not known here.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="options">The settings of the backups.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class BackupStatusReader(MasterDbContext master, IOptions<BackupOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// Reads the platform and every active or suspended organization.
    /// </summary>
    /// <param name="only">Only the backups begun so (the readiness judges the schedule); <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The platform first, then the organizations by their code.</returns>
    public async Task<List<BackupStatus>> ReadAllAsync(BackupTrigger? only, CancellationToken cancellationToken)
    {
        var organizations = await master.Organizations.AsNoTracking()
            .Where(static o => o.State == OrganizationState.Active || o.State == OrganizationState.Suspended)
            .OrderBy(static o => o.Code)
            .ToListAsync(cancellationToken);
        var runs = only is { } trigger ? master.BackupRuns.Where(r => r.Trigger == trigger) : master.BackupRuns;
        var good = await ReadNewestAsync(runs.Where(static r => r.Outcome == BackupOutcome.Succeeded), cancellationToken);
        var failed = await ReadNewestAsync(runs.Where(static r => r.Outcome == BackupOutcome.Failed), cancellationToken);
        var newest = await ReadNewestAsync(runs, cancellationToken);
        var statuses = new List<BackupStatus> { Judge(BackupTarget.Platform, null) };
        statuses.AddRange(organizations.Select(o => Judge(new BackupTarget(o.Id, o.Code), o)));
        return statuses;

        // Puts the newest runs of a target together.
        BackupStatus Judge(BackupTarget target, Organization? organization)
        {
            var key = target.OrganizationId ?? Guid.Empty;
            var newestGood = good.GetValueOrDefault(key);

            // A suspended organization is not on the schedule: its last backup only shows.
            var expected = organization is null || organization.State == OrganizationState.Active;
            var attention = expected && NeedsAttention(newestGood, failed.GetValueOrDefault(key), organization?.CreatedAt);
            return new BackupStatus(target, organization?.Name, newestGood, newest.GetValueOrDefault(key), attention);
        }
    }

    /// <summary>
    /// Reads the newest run of each target.
    /// </summary>
    /// <param name="runs">The runs to choose among.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The runs by the organization; the platform's under the empty identifier.</returns>
    private static async Task<Dictionary<Guid, BackupRun>> ReadNewestAsync(IQueryable<BackupRun> runs, CancellationToken cancellationToken)
    {
        // A run nothing of its target follows. Not a group's first row: the platform's runs have no organization, and the
        // join of such a group compares the keys as SQL does, where nothing equals an absent one.
        var newest = await runs.AsNoTracking()
            .Where(r => !runs.Any(o => o.OrganizationId == r.OrganizationId
                && (o.StartedAt > r.StartedAt || (o.StartedAt == r.StartedAt && o.Id.CompareTo(r.Id) > 0))))
            .ToListAsync(cancellationToken);
        return newest.ToDictionary(static r => r.OrganizationId ?? Guid.Empty);
    }

    /// <summary>
    /// Whether somebody should look at the backups of a target.
    /// </summary>
    /// <param name="good">Its newest good backup.</param>
    /// <param name="failed">Its newest failure.</param>
    /// <param name="createdAt">When the organization was created: a new one has no backup yet.</param>
    /// <returns>The result.</returns>
    private bool NeedsAttention(BackupRun? good, BackupRun? failed, DateTimeOffset? createdAt)
    {
        var oldest = timeProvider.GetUtcNow().AddHours(-options.Value.WarnAfterHours);
        if (good is null)
        {
            return failed is not null || createdAt is not { } created || created < oldest;
        }

        return good.StartedAt < oldest || good.Problem is not null || failed?.StartedAt > good.StartedAt;
    }
}
