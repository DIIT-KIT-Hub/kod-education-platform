using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Dtos;

/// <summary>
/// A counterparty a document names.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
public sealed record CounterpartyRefDto(Guid Id, string Name)
{
    /// <summary>
    /// The counterparties of a document in the alphabetical order.
    /// </summary>
    /// <param name="counterparties">The counterparties.</param>
    /// <returns>What the document shows of them.</returns>
    internal static IReadOnlyList<CounterpartyRefDto> Of(IEnumerable<Counterparty> counterparties)
        => [.. counterparties.OrderBy(static c => c.Name, StringComparer.CurrentCultureIgnoreCase).Select(static c => new CounterpartyRefDto(c.Id, c.Name))];
}
