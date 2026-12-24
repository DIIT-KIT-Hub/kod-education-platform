using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// The counterparties of the directory an import may update, found by what a file names them by.
/// </summary>
/// <param name="counterparties">The counterparties.</param>
internal sealed class KnownCounterparties(IReadOnlyList<Counterparty> counterparties)
{
    /// <summary>
    /// Those with a code, by it.
    /// </summary>
    private readonly ILookup<string, Counterparty> _byCode = counterparties
        .Where(static c => c.Edrpou is not null || c.TaxNumber is not null)
        .ToLookup(static c => (c.Edrpou ?? c.TaxNumber)!, StringComparer.Ordinal);

    /// <summary>
    /// The people without a code, by their names.
    /// </summary>
    private readonly ILookup<string, Counterparty> _byName = counterparties
        .Where(static c => c.Edrpou is null && c.TaxNumber is null)
        .ToLookup(static c => c.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Finds what a plan names. The two kinds of codes differ in length, so one is never taken for the other.
    /// </summary>
    /// <param name="plan">The counterparty of a file.</param>
    /// <returns>The counterparties: at most one with the code, or every person of the name.</returns>
    public IEnumerable<Counterparty> FindFor(CounterpartyImportPlan plan)
        => (plan.Edrpou ?? plan.TaxNumber) is { } code ? _byCode[code] : _byName[plan.Head.Name ?? string.Empty];
}
