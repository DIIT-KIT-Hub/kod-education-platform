using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.DeleteNonWorkingDay;

/// <summary>
/// Takes a day out of the calendar.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Saves the calendar.</param>
internal sealed class DeleteNonWorkingDayHandler(OrganizationDbContext db, AppealCatalogDesk desk) : IRequestHandler<DeleteNonWorkingDayCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteNonWorkingDayCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var day = await db.NonWorkingDays.FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
        return day is null
            ? AppealCatalogDesk.DayNotFound()
            : await desk.SaveDayAsync(day, AuditActions.NonWorkingDayDeleted, () => db.NonWorkingDays.Remove(day), cancellationToken);
    }
}
