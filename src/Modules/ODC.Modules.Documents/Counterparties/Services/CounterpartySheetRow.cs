namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// A row of a file of counterparties: one counterparty with at most one of its contacts (a counterparty with several takes
/// a row for each). An empty cell is <see langword="null"/>.
/// </summary>
/// <param name="RowNumber">The number of the row in the file.</param>
/// <param name="Kind">Who the counterparty is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code.</param>
/// <param name="Address">The address.</param>
/// <param name="ContactName">The contact's full name.</param>
/// <param name="Position">The contact's position.</param>
/// <param name="Email">The contact's e-mail address.</param>
/// <param name="Phone">The contact's phone.</param>
internal sealed record CounterpartySheetRow(
    int RowNumber,
    string? Kind,
    string? Name,
    string? ShortName,
    string? Code,
    string? Address,
    string? ContactName,
    string? Position,
    string? Email,
    string? Phone)
{
    /// <summary>
    /// Gets a value indicating whether the row holds a contact.
    /// </summary>
    public bool HasContact => (ContactName ?? Position ?? Email ?? Phone) is not null;
}
