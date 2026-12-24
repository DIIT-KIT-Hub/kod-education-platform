using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;

/// <summary>
/// Adds the counterparty.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class CreateCounterpartyHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<CreateCounterpartyCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateCounterpartyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var counterparty = new Counterparty(request.Data.Kind, request.Data.Name, request.Data.Code);
            desk.Apply(counterparty, request.Data);
            db.Counterparties.Add(counterparty);
            var saved = await desk.SaveAsync(counterparty, AuditActions.CounterpartyCreated, cancellationToken);
            return saved.IsSuccess ? counterparty.Id : saved.Error;
        });
    }
}
