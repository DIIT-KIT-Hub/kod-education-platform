using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyContacts;

/// <summary>
/// Asks the directory.
/// </summary>
/// <param name="directory">The directory of counterparties.</param>
internal sealed class ListCounterpartyContactsHandler(CounterpartyDirectory directory) : IRequestHandler<ListCounterpartyContactsQuery, IReadOnlyList<CounterpartyContactOptionDto>>
{
    /// <inheritdoc />
    public Task<IReadOnlyList<CounterpartyContactOptionDto>> HandleAsync(ListCounterpartyContactsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return directory.FindContactsAsync(request.Search, cancellationToken);
    }
}
