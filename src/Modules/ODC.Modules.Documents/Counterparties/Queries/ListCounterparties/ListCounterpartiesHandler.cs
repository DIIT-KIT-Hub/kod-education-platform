using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterparties;

/// <summary>
/// Pages the directory.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
internal sealed class ListCounterpartiesHandler(OrganizationDbContext db, CounterpartyDesk desk) : IRequestHandler<ListCounterpartiesQuery, PagedResult<CounterpartyListItemDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<CounterpartyListItemDto>> HandleAsync(ListCounterpartiesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var whole = desk.KeepsDirectory;
        var page = await Sort(CounterpartyDesk.Filter(db.Counterparties.AsNoTracking(), request.Search, request.Kind, request.IsActive), request, whole)
            .ThenById()
            .ToPagedResultAsync(
                static rows => rows.Select(static c => new CounterpartyListItemDto(c.Id, c.Kind, c.Name, c.ShortName, c.Edrpou ?? c.TaxNumber, c.IsActive, c.Contacts.Count)),
                request,
                cancellationToken);
        return page with { Items = [.. page.Items.Select(c => c with { Code = CounterpartyCodes.Show(c.Kind, c.Code, whole) })] };
    }

    /// <summary>
    /// Sorts the counterparties by the asked column, the equal ones by the name. By the code only for whoever is shown it
    /// whole: the order would tell of a masked taxpayer number.
    /// </summary>
    /// <param name="found">The counterparties.</param>
    /// <param name="request">The sort key and the direction (by the name without a key).</param>
    /// <param name="showsCodes">Whether the user is shown every code whole.</param>
    /// <returns>The sorted query.</returns>
    private static IOrderedQueryable<Counterparty> Sort(IQueryable<Counterparty> found, ListCounterpartiesQuery request, bool showsCodes) => request.SortBy switch
    {
        // Enums are stored as names: ordered as the form offers them.
        "kind" => found.OrderByDirection(static c => c.Kind == CounterpartyKind.LegalEntity ? 0 : c.Kind == CounterpartyKind.Entrepreneur ? 1 : 2, request.IsDescending).ThenBy(static c => c.Name),
        "code" when showsCodes => request.IsDescending
            ? found.OrderBy(static c => (c.Edrpou ?? c.TaxNumber) == null).ThenByDescending(static c => c.Edrpou ?? c.TaxNumber).ThenBy(static c => c.Name)
            : found.OrderBy(static c => (c.Edrpou ?? c.TaxNumber) == null).ThenBy(static c => c.Edrpou ?? c.TaxNumber).ThenBy(static c => c.Name),
        "contacts" => found.OrderByDirection(static c => c.Contacts.Count, request.IsDescending).ThenBy(static c => c.Name),
        _ => found.OrderByDirection(static c => c.Name, request.IsDescending),
    };
}
