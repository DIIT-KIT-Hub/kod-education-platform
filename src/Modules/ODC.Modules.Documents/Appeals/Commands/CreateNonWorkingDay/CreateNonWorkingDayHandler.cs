using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CreateNonWorkingDay;

/// <summary>
/// Adds a day to the calendar. Deadlines that were counted already stay as they are.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Saves the calendar.</param>
internal sealed class CreateNonWorkingDayHandler(OrganizationDbContext db, AppealCatalogDesk desk) : IRequestHandler<CreateNonWorkingDayCommand, Result<Guid>>
{
    /// <inheritdoc />
    public Task<Result<Guid>> HandleAsync(CreateNonWorkingDayCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var day = new NonWorkingDay(request.Day, request.Name);
            var saved = await desk.SaveDayAsync(day, AuditActions.NonWorkingDayCreated, () => db.NonWorkingDays.Add(day), cancellationToken);
            return saved.IsSuccess ? day.Id : saved.Error;
        });
    }
}
