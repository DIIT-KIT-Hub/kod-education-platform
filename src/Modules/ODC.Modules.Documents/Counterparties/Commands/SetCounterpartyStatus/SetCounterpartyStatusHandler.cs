using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;

/// <summary>
/// Changes the state; the same state again changes nothing.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class SetCounterpartyStatusHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<SetCounterpartyStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SetCounterpartyStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var counterparty = await db.Counterparties.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (counterparty is null)
        {
            return CounterpartyDesk.NotFound();
        }

        if (counterparty.IsActive == request.IsActive)
        {
            return Result.Success();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            counterparty.SetActive(request.IsActive);
            return await desk.SaveAsync(counterparty, request.IsActive ? AuditActions.CounterpartyActivated : AuditActions.CounterpartyDeactivated, cancellationToken);
        });
    }
}
