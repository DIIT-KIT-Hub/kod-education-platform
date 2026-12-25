using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Deadlines.Services;

/// <summary>
/// Reads the working days of the organization (scoped, once per unit of work): the one calendar of the citizens' appeals and
/// of the resolutions. The keeper of the appeals names the days nobody works.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class WorkCalendars(OrganizationDbContext db)
{
    /// <summary>
    /// The calendar once it is read.
    /// </summary>
    private WorkCalendar? _calendar;

    /// <summary>
    /// The working days of the organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The calendar.</returns>
    public async Task<WorkCalendar> GetAsync(CancellationToken cancellationToken)
        => _calendar ??= new(await db.NonWorkingDays.AsNoTracking().Select(static d => d.Day).ToListAsync(cancellationToken));
}
