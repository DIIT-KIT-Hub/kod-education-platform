using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;

/// <summary>
/// Changes the counterparty.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class UpdateCounterpartyHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<UpdateCounterpartyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateCounterpartyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var counterparty = await db.Counterparties.Include(static c => c.Contacts).FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (counterparty is null)
        {
            return CounterpartyDesk.NotFound();
        }

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, counterparty)))
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            desk.Apply(counterparty, request.Data);
            return await desk.SaveAsync(counterparty, AuditActions.CounterpartyUpdated, cancellationToken);
        });
    }
}
