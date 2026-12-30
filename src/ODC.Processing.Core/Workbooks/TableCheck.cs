namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// Decides whether the rows a processing service answers with may be used: no more of them, and no more in them, than was
/// asked for. The cabinet trusts nothing else the service says.
/// </summary>
public static class TableCheck
{
    /// <summary>
    /// The last row of a sheet.
    /// </summary>
    private const int LastRow = 1_048_576;

    /// <summary>
    /// Checks a table.
    /// </summary>
    /// <param name="table">The rows.</param>
    /// <param name="maxRows">The most rows asked for.</param>
    /// <param name="maxColumns">The most columns asked for.</param>
    /// <returns>Whether it keeps to them and to the limits of every table.</returns>
    public static bool Passes(TableRows table, int maxRows, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.FirstRow is < 1 or > LastRow || table.Rows.Count > maxRows)
        {
            return false;
        }

        long characters = 0;
        var cells = 0;
        foreach (var row in table.Rows)
        {
            if (row.Count > maxColumns)
            {
                return false;
            }

            foreach (var text in row)
            {
                characters += text.Length;
                cells += text.Length == 0 ? 0 : 1;
                if (characters > TableBudget.MaxCharacters || cells > TableBudget.MaxCells || text.Contains('\0', StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Whether a text is the address of a cell, as a refusal may name one.
    /// </summary>
    /// <param name="address">The text.</param>
    /// <returns>Whether it is one to three capital letters and a number of at most seven digits.</returns>
    public static bool IsCell(string? address)
    {
        if (address is null)
        {
            return false;
        }

        var letters = address.TakeWhile(char.IsAsciiLetterUpper).Count();
        var digits = address.Length - letters;
        return letters is >= 1 and <= 3 && digits is >= 1 and <= 7 && address.AsSpan(letters).IndexOfAnyExceptInRange('0', '9') < 0;
    }
}
