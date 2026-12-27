using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;

/// <summary>
/// Reads the maintenances from the master database, with the names of the administrators.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ListMaintenanceWindowsHandler(MasterDbContext db, TimeProvider timeProvider) : IRequestHandler<ListMaintenanceWindowsQuery, Result<PagedResult<MaintenanceWindowDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<MaintenanceWindowDto>>> HandleAsync(ListMaintenanceWindowsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var windows = db.MaintenanceWindows.AsNoTracking();
        var descending = request.IsDescending;

        // Equal ones keep the order of the list without one: the newest first. A window that has not ended has no end, which
        // comes last either way; the operator's command and the clock have no name and stand before the administrators.
        var ordered = request.SortBy switch
        {
            "planned" => windows.OrderByDirection(static w => w.StartsAt, descending),
            "mode" => windows.OrderByDirection(static w => w.Mode == MaintenanceMode.ReadOnly ? 0 : 1, descending),
            "ended" => descending ? windows.OrderBy(static w => w.EndedAt == null).ThenByDescending(static w => w.EndedAt) : windows.OrderBy(static w => w.EndedAt),
            "outcome" => windows.OrderByDirection(static w => w.IsOpen ? 0 : w.Outcome == MaintenanceOutcome.Completed ? 1 : 2, descending),
            "createdBy" => windows.OrderByDirection(w => db.Users.Where(u => u.Id == w.CreatedById).Select(static u => u.LastName + " " + u.FirstName).FirstOrDefault() ?? string.Empty, descending),
            "endedBy" => windows.OrderByDirection(w => db.Users.Where(u => u.Id == w.EndedById).Select(static u => u.LastName + " " + u.FirstName).FirstOrDefault() ?? string.Empty, descending),
            _ => windows.OrderByDescending(static w => w.IsOpen),
        };
        var page = await ordered.ThenByDescending(static w => w.StartsAt).ThenByDescending(static w => w.Id).ToPagedResultAsync(request, cancellationToken);
        var names = await ReadNamesAsync(page.Items, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var items = page.Items.Select(window => Describe(window, names, now)).ToList();
        return new PagedResult<MaintenanceWindowDto>(items, page.Page, page.PageSize, page.TotalCount);
    }

    /// <summary>
    /// Describes a window at a moment.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="names">The names of the administrators.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The description.</returns>
    private static MaintenanceWindowDto Describe(MaintenanceWindow window, Dictionary<Guid, string> names, DateTimeOffset now) => new(
        window.Id,
        window.Mode,
        window.StartsAt,
        window.EndsAt,
        window.AnnouncedFrom,
        window.EndsAutomatically,
        window.MessageUk,
        window.MessageEn,
        window.CreatedAt,
        window.CreatedById is { } creator ? names.GetValueOrDefault(creator) : null,
        window.EndedAt,
        window.EndedById is { } ender ? names.GetValueOrDefault(ender) : null,
        window.Outcome,
        window.IsOpen,
        window.PhaseAt(now),
        window.IsOverrunAt(now),
        window.Revision);

    /// <summary>
    /// Reads the names of whoever planned or ended the windows of a page.
    /// </summary>
    /// <param name="windows">The windows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names by account.</returns>
    private async Task<Dictionary<Guid, string>> ReadNamesAsync(IReadOnlyList<MaintenanceWindow> windows, CancellationToken cancellationToken)
    {
        var people = windows.SelectMany(static w => new[] { w.CreatedById, w.EndedById }).OfType<Guid>().Distinct().ToList();
        return people.Count == 0
            ? []
            : (await db.Users.AsNoTracking().Where(u => people.Contains(u.Id)).ToListAsync(cancellationToken)).ToDictionary(static u => u.Id, static u => u.FullName);
    }
}
