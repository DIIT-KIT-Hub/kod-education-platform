using Microsoft.Extensions.Options;
using ODC.Modules.Organizations.Backups.Dtos;
using ODC.Modules.Organizations.Backups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;

/// <summary>
/// Reads the newest backups.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="reader">Reads and judges the records.</param>
/// <param name="options">The settings of the backups.</param>
internal sealed class GetBackupStatusHandler(MasterDbContext db, BackupStatusReader reader, IOptions<BackupOptions> options) : IRequestHandler<GetBackupStatusQuery, Result<BackupStatusDto>>
{
    /// <inheritdoc />
    public async Task<Result<BackupStatusDto>> HandleAsync(GetBackupStatusQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var statuses = await reader.ReadAllAsync(only: null, cancellationToken);
        var runs = statuses.SelectMany(static s => new[] { s.NewestGood, s.Newest }).OfType<BackupRun>().DistinctBy(static r => r.Id).ToList();
        var described = (await BackupRuns.DescribeAsync(db, runs, cancellationToken)).ToDictionary(static r => r.Id);
        var targets = statuses.ConvertAll(status =>
        {
            var good = Find(described, status.NewestGood);
            var newest = Find(described, status.Newest);
            return new BackupTargetDto(status.Target.OrganizationId, status.Target.Code, status.Name, status.NeedsAttention, good, newest);
        });
        var schedule = options.Value.Schedule;
        return new BackupStatusDto(schedule.Enabled, schedule.Hour, options.Value.WarnAfterHours, targets);
    }

    /// <summary>
    /// Finds the description of a record.
    /// </summary>
    /// <param name="described">The descriptions.</param>
    /// <param name="run">The record, if there is one.</param>
    /// <returns>The description, if there is one.</returns>
    private static BackupRunDto? Find(Dictionary<Guid, BackupRunDto> described, BackupRun? run) => run is null ? null : described[run.Id];
}
