using Microsoft.EntityFrameworkCore;
using ODC.Modules.Organizations.Backups.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Organizations.Backups.Services;

/// <summary>
/// Turns the records of the backups into answers.
/// </summary>
internal static class BackupRuns
{
    /// <summary>
    /// Describes backups with the names of whoever asked for them.
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="runs">The records.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backups in the same order.</returns>
    public static async Task<List<BackupRunDto>> DescribeAsync(MasterDbContext db, List<BackupRun> runs, CancellationToken cancellationToken)
    {
        var people = runs.Where(static r => r.RequestedById is not null).Select(static r => r.RequestedById!.Value).Distinct().ToList();
        var names = people.Count == 0
            ? new Dictionary<Guid, string>()
            : (await db.Users.AsNoTracking().Where(u => people.Contains(u.Id)).ToListAsync(cancellationToken)).ToDictionary(static u => u.Id, static u => u.FullName);
        return runs.ConvertAll(run => Describe(run, run.RequestedById is { } person ? names.GetValueOrDefault(person) : null));
    }

    /// <summary>
    /// Describes one backup.
    /// </summary>
    /// <param name="run">The record.</param>
    /// <param name="requestedBy">The name of whoever asked for it.</param>
    /// <returns>The backup.</returns>
    private static BackupRunDto Describe(BackupRun run, string? requestedBy) => new(
        run.Id,
        run.OrganizationId,
        run.Code,
        run.Trigger,
        requestedBy,
        run.StartedAt,
        run.FinishedAt,
        run.Outcome,
        run.Folder,
        run.SizeBytes,
        run.VerifiedAt,
        run.Problem);
}
