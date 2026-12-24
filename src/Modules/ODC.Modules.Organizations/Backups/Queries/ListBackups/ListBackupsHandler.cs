using Microsoft.EntityFrameworkCore;
using ODC.Modules.Organizations.Backups.Dtos;
using ODC.Modules.Organizations.Backups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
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

        var page = await runs.OrderByDescending(static r => r.StartedAt).ThenByDescending(static r => r.Id).ToPagedResultAsync(request, cancellationToken);
        var items = await BackupRuns.DescribeAsync(db, [.. page.Items], cancellationToken);
        return new PagedResult<BackupRunDto>(items, page.Page, page.PageSize, page.TotalCount);
    }
}
