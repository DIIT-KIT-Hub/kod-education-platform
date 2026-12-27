using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Organizations.Backups.Dtos;
using ODC.Modules.Organizations.Backups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Backups.Queries.ListBackups;

/// <summary>
/// Reads the records of the backups.
/// </summary>
/// <param name="db">The master database.</param>
internal sealed class ListBackupsHandler(MasterDbContext db) : IRequestHandler<ListBackupsQuery, Result<PagedResult<BackupRunDto>>>
{
    /// <summary>
    /// The outcomes in the order of their meaning: waiting, under way, made, made with a problem, interrupted, failed.
    /// </summary>
    private static readonly Expression<Func<BackupRun, int>> OutcomeRank = static r =>
        r.Outcome == BackupOutcome.Queued
            ? 0
            : r.Outcome == BackupOutcome.Running
                ? 1
                : r.Outcome == BackupOutcome.Interrupted ? 4 : r.Outcome == BackupOutcome.Failed ? 5 : r.Problem == null ? 2 : 3;

    /// <inheritdoc />
    public async Task<Result<PagedResult<BackupRunDto>>> HandleAsync(ListBackupsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var runs = db.BackupRuns.AsNoTracking();
        if (request.Platform == true)
        {
            runs = runs.Where(static r => r.OrganizationId == null);
        }
        else if (request.OrganizationId is { } organization)
        {
            runs = runs.Where(r => r.OrganizationId == organization);
        }

        // Equal ones keep the order of the list without one: the newest first. What a backup has not (a size, a moment it was
        // read back) comes last either way.
        var descending = request.IsDescending;
        var ordered = request.SortBy switch
        {
            // The platform before the organizations, which go by the name they have now, else by their code then.
            "what" => runs.OrderByDirection(r => r.OrganizationId == null ? string.Empty : db.Organizations.Where(o => o.Id == r.OrganizationId).Select(static o => o.Name).FirstOrDefault() ?? r.Code, descending),
            "when" => runs.OrderByDirection(static r => r.StartedAt, descending),
            "size" => descending ? runs.OrderBy(static r => r.SizeBytes == null).ThenByDescending(static r => r.SizeBytes) : runs.OrderBy(static r => r.SizeBytes),
            "outcome" => runs.OrderByDirection(OutcomeRank, descending),
            "verified" => descending ? runs.OrderBy(static r => r.VerifiedAt == null).ThenByDescending(static r => r.VerifiedAt) : runs.OrderBy(static r => r.VerifiedAt),
            _ => runs.OrderByDescending(static r => r.StartedAt),
        };
        var page = await ordered.ThenByDescending(static r => r.StartedAt).ThenByDescending(static r => r.Id).ToPagedResultAsync(request, cancellationToken);
        var items = await BackupRuns.DescribeAsync(db, [.. page.Items], cancellationToken);
        return new PagedResult<BackupRunDto>(items, page.Page, page.PageSize, page.TotalCount);
    }
}
