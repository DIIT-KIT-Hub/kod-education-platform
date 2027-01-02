using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;

/// <summary>
/// Reads the counterparty.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class GetCounterpartyHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<GetCounterpartyQuery, Result<CounterpartyDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<CounterpartyDetailsDto>> HandleAsync(GetCounterpartyQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await db.Counterparties.AsNoTracking()
            .Include(static c => c.Contacts)
            .Where(c => c.Id == request.Id)
            .Select(static c => new { Counterparty = c, Version = EF.Property<uint>(c, Revisions.Version) })
            .FirstOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return CounterpartyDesk.NotFound();
        }

        var counterparty = found.Counterparty;

        var keeps = desk.KeepsDirectory;
        var isUsed = !keeps
            || await db.DocumentCounterparties.AnyAsync(c => c.CounterpartyId == request.Id, cancellationToken)
            || await db.SentVersionCounterparties.AnyAsync(c => c.CounterpartyId == request.Id, cancellationToken)
            || await db.Set<DealRoomCounterparty>().AnyAsync(c => c.CounterpartyId == request.Id, cancellationToken);
        return new CounterpartyDetailsDto(
            counterparty.Id,
            counterparty.Kind,
            counterparty.Name,
            counterparty.ShortName,
            CounterpartyCodes.Show(counterparty.Kind, counterparty.Edrpou ?? counterparty.TaxNumber, keeps),
            counterparty.Address,
            counterparty.Note,
            counterparty.IsActive,
            counterparty.CreatedAt,
            counterparty.UpdatedAt,
            [.. counterparty.Contacts.OrderBy(static c => c.Order).Select(static c => new CounterpartyContactDto(c.Id, c.FullName, c.JobTitle, c.Email, c.Phone, c.Note))],
            CanManage: keeps,
            CanDelete: !isUsed,
            Revision: Revisions.Of(found.Version));
    }
}
