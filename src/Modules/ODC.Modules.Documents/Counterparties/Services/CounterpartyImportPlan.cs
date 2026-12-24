using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// The rows of a file that name one counterparty.
/// </summary>
/// <param name="Head">The first of them, which says everything but the contacts.</param>
/// <param name="Kind">Who the counterparty is.</param>
/// <param name="Edrpou">The code of a legal entity.</param>
/// <param name="TaxNumber">The taxpayer number of a person.</param>
internal sealed record CounterpartyImportPlan(CounterpartySheetRow Head, CounterpartyKind Kind, string? Edrpou, string? TaxNumber)
{
    /// <summary>
    /// Gets the contacts of the rows, each with its row.
    /// </summary>
    public List<(int Row, CounterpartyContactData Contact)> Contacts { get; } = [];
}
