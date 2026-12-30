namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// Reads an uploaded table as texts, in whichever process: the processing service, or the cabinet itself without one. What a
/// stranger's file holds is never evaluated, and every bound of <see cref="WorkbookGuard"/> and <see cref="TableBudget"/>
/// holds in both.
/// </summary>
public static class TableReader
{
    /// <summary>
    /// The largest file.
    /// </summary>
    public const long MaxFileSize = 5L * 1024 * 1024;

    /// <summary>
    /// The most rows anybody may ask for (ten thousand and the header).
    /// </summary>
    public const int MaxRows = 10_001;

    /// <summary>
    /// The most columns anybody may ask for.
    /// </summary>
    public const int MaxColumns = 100;

    /// <summary>
    /// Reads a table. It takes the thread until it is done, 20 seconds at most but for the last step.
    /// </summary>
    /// <param name="content">The file, at its start; it stays the caller's.</param>
    /// <param name="kind">How it is written.</param>
    /// <param name="maxRows">The most rows (the header included).</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>The rows, or why there are none. It throws nothing for a file, whatever the file is.</returns>
    public static TableOutcome Read(Stream content, TableKind kind, int maxRows, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            var table = kind == TableKind.Csv
                ? CsvTableReader.Read(content, maxRows, maxColumns)
                : WorkbookReader.Read(Seekable(content), maxRows, maxColumns);
            return new TableOutcome(TableVerdict.Read, table);
        }
        catch (TableRefusedException refusal)
        {
            return new TableOutcome(refusal.Verdict, Cell: refusal.Cell);
        }
        catch (OutOfMemoryException)
        {
            return new TableOutcome(TableVerdict.TooLarge);
        }
        catch (Exception)
        {
            // The libraries throw exceptions of many kinds for a damaged file.
            return new TableOutcome(TableVerdict.Unreadable);
        }
    }

    /// <summary>
    /// A seekable copy of an upload when it cannot seek itself (the package is read twice: checked, then opened).
    /// </summary>
    /// <param name="content">The upload.</param>
    /// <returns>A seekable stream.</returns>
    private static Stream Seekable(Stream content)
    {
        if (content.CanSeek)
        {
            return content;
        }

        var copy = new MemoryStream();
        content.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }
}
