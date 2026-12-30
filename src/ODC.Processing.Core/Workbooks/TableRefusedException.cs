namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// Ends the reading of a table that is refused; it never leaves <see cref="TableReader"/>.
/// </summary>
/// <param name="verdict">Why.</param>
/// <param name="cell">The address of the cell, when one is to blame.</param>
internal sealed class TableRefusedException(TableVerdict verdict, string? cell = null) : Exception($"The table was refused: {verdict}.")
{
    /// <summary>
    /// Gets why it is refused.
    /// </summary>
    public TableVerdict Verdict { get; } = verdict;

    /// <summary>
    /// Gets the address of the cell.
    /// </summary>
    public string? Cell { get; } = cell;
}
