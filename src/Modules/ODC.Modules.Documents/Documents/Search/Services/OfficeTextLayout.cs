namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Keeps the lines of an office document while its XML is read: a paragraph is a line, and a row of a table is one line
/// whose cells stand apart, so an amount stays beside its name.
/// </summary>
/// <param name="text">Where the text goes; it keeps the lines.</param>
internal sealed class OfficeTextLayout(TextCollector text)
{
    /// <summary>
    /// How deep in cells the reading is.
    /// </summary>
    private int _cells;

    /// <summary>
    /// How many paragraphs of the cell were begun.
    /// </summary>
    private int _paragraphs;

    /// <summary>
    /// Takes the beginning of an element.
    /// </summary>
    /// <param name="name">Its local name.</param>
    /// <param name="isEmpty">Whether it ends at once.</param>
    public void Begin(string name, bool isEmpty)
    {
        if (isEmpty)
        {
            Break(name);
        }
        else if (IsCell(name))
        {
            _cells++;
            _paragraphs = 0;
        }
        else if (IsParagraph(name) && _cells > 0 && _paragraphs++ > 0)
        {
            text.Line();
        }
    }

    /// <summary>
    /// Takes the end of an element.
    /// </summary>
    /// <param name="name">Its local name.</param>
    public void End(string name)
    {
        if (IsCell(name) && _cells > 0)
        {
            _cells--;
        }

        Break(name);
    }

    /// <summary>
    /// Whether an element is a cell of a table.
    /// </summary>
    /// <param name="name">Its local name.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsCell(string name) => name is "tc" or "table-cell" or "c";

    /// <summary>
    /// Whether an element is a paragraph.
    /// </summary>
    /// <param name="name">Its local name.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsParagraph(string name) => name is "p" or "h";

    /// <summary>
    /// Ends a line or a cell after an element that does.
    /// </summary>
    /// <param name="name">Its local name.</param>
    private void Break(string name)
    {
        if (name is "br" or "cr" or "line-break" or "tr" or "table-row" or "row" or "si" || (IsParagraph(name) && _cells == 0))
        {
            text.Line();
        }
        else if (name == "tab" || IsCell(name))
        {
            text.Cell();
        }
    }
}
