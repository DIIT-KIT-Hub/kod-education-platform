namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// The rows of an uploaded table as texts, from the first one in use to the last; an empty cell is an empty text.
/// </summary>
/// <param name="FirstRow">The number of the first of them in the file.</param>
/// <param name="Rows">The rows.</param>
public sealed record UploadedTable(int FirstRow, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>
    /// Among how many first rows the names of the columns are looked for.
    /// </summary>
    private const int DeepestHeader = 20;

    /// <summary>
    /// The number a row has in the file, by which its mistakes are named.
    /// </summary>
    /// <param name="index">Its place in <see cref="Rows"/>.</param>
    /// <returns>The number.</returns>
    public int NumberOf(int index) => FirstRow + index;

    /// <summary>
    /// Finds the row with the names of the columns: a file the cabinet made begins with its title.
    /// </summary>
    /// <param name="isHeader">Whether a row names every column a table cannot do without.</param>
    /// <returns>Its place in <see cref="Rows"/>; the first row when none of the first ones does.</returns>
    public int FindHeader(Func<IReadOnlyList<string>, bool> isHeader)
    {
        ArgumentNullException.ThrowIfNull(isHeader);
        for (var i = 0; i < Math.Min(Rows.Count, DeepestHeader); i++)
        {
            if (isHeader(Rows[i]))
            {
                return i;
            }
        }

        return 0;
    }
}
