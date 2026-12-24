using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;

/// <summary>
/// Finds the counterparties.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class ListCounterpartyOptionsHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<ListCounterpartyOptionsQuery, IReadOnlyList<CounterpartyOptionDto>>
{
    /// <summary>
    /// How many counterparties are offered at once.
    /// </summary>
    private const int MaxOptions = 20;

    /// <inheritdoc />
    public async Task<IReadOnlyList<CounterpartyOptionDto>> HandleAsync(ListCounterpartyOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await CounterpartyDesk.Filter(db.Counterparties.AsNoTracking(), request.Search, kind: null, isActive: true)
            .OrderBy(static c => c.Name)
            .ThenById()
            .Take(MaxOptions)
            .Select(static c => new CounterpartyOptionDto(c.Id, c.Kind, c.Name, c.ShortName, c.Edrpou ?? c.TaxNumber))
            .ToListAsync(cancellationToken);
        var whole = desk.KeepsDirectory;
        return found.ConvertAll(c => c with { Code = CounterpartyCodes.Show(c.Kind, c.Code, whole) });
    }
}
