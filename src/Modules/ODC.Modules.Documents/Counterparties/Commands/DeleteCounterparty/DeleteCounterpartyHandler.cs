using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.DeleteCounterparty;

/// <summary>
/// Deletes the counterparty unless a document names it, now or as it was last sent, or a deal room does.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class DeleteCounterpartyHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<DeleteCounterpartyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteCounterpartyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var counterparty = await db.Counterparties.Include(static c => c.Contacts).FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (counterparty is null)
        {
            return CounterpartyDesk.NotFound();
        }

        if (await db.DocumentCounterparties.AnyAsync(c => c.CounterpartyId == request.Id, cancellationToken)
            || await db.SentVersionCounterparties.AnyAsync(c => c.CounterpartyId == request.Id, cancellationToken)
            || await db.Set<DealRoomCounterparty>().AnyAsync(c => c.CounterpartyId == request.Id, cancellationToken))
        {
            return CounterpartyDesk.InUse();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            db.Counterparties.Remove(counterparty);
            return await desk.SaveAsync(counterparty, AuditActions.CounterpartyDeleted, cancellationToken);
        });
    }
}
