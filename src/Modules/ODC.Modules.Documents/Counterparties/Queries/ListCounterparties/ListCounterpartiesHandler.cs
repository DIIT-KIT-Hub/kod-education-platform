using Microsoft.EntityFrameworkCore;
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
        var page = await CounterpartyDesk.Filter(db.Counterparties.AsNoTracking(), request.Search, request.Kind, request.IsActive)
            .OrderByDirection(static c => c.Name, request.IsDescending)
            .ThenById()
            .ToPagedResultAsync(
                static rows => rows.Select(static c => new CounterpartyListItemDto(c.Id, c.Kind, c.Name, c.ShortName, c.Edrpou ?? c.TaxNumber, c.IsActive, c.Contacts.Count)),
                request,
                cancellationToken);
        var whole = desk.KeepsDirectory;
        return page with { Items = [.. page.Items.Select(c => c with { Code = CounterpartyCodes.Show(c.Kind, c.Code, whole) })] };
    }
}
