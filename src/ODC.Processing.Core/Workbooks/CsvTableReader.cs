using CsvHelper;

namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// Reads the records of a CSV file. The separator (comma, semicolon, tab or vertical bar) is detected from the start of the
/// file, UTF-8 is read with or without a byte order mark (UTF-16 is detected from its mark), and badly quoted fields are
/// recovered instead of refusing the file.
/// </summary>
internal static class CsvTableReader
{
    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="maxRows">The most records.</param>
    /// <param name="maxColumns">The most fields of one that hold something.</param>
    /// <returns>The records.</returns>
    /// <exception cref="TableRefusedException">There are too many of them, or they hold too much.</exception>
    public static TableRows Read(Stream content, int maxRows, int maxColumns)
    {
        var budget = new TableBudget();
        using var csv = CsvReader.Create(content, CsvReaderOptions.Default with { HasHeader = false }, leaveOpen: true);
        var rows = new List<IReadOnlyList<string>>();
        while (csv.Read())
        {
            if (rows.Count == maxRows)
            {
                throw new TableRefusedException(TableVerdict.TooManyRows);
            }

            rows.Add(ReadRecord(csv, maxColumns, budget));
        }

        return new TableRows(1, rows);
    }

    /// <summary>
    /// Reads the fields of the record the reader is at.
    /// </summary>
    /// <param name="csv">The reader.</param>
    /// <param name="maxColumns">The most fields that hold something.</param>
    /// <param name="budget">What the reading may take.</param>
    /// <returns>The fields.</returns>
    private static List<string> ReadRecord(CsvReader csv, int maxColumns, TableBudget budget)
    {
        var row = new List<string>(Math.Min(csv.FieldCount, maxColumns));
        for (var i = 0; i < csv.FieldCount; i++)
        {
            var text = CellText.Clean(csv.GetString(i));
            if (text.Length == 0)
            {
                budget.Tick();
            }
            else if (i < maxColumns)
            {
                budget.TakeCell(text.Length);
            }
            else
            {
                throw new TableRefusedException(TableVerdict.TooWide);
            }

            if (i < maxColumns)
            {
                row.Add(text);
            }
        }

        return row;
    }
}
