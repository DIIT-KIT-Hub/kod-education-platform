namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The columns the pages of a register show.
/// </summary>
/// <param name="Shown">Their places among the columns of the register.</param>
/// <param name="Widths">How wide they want to be.</param>
/// <param name="Left">The sentence that names the columns left out, if there are any.</param>
internal sealed record ReportColumnChoice(IReadOnlyList<int> Shown, ReportColumnWidths Widths, string? Left)
{
    /// <summary>
    /// The table of the pages.
    /// </summary>
    /// <param name="table">The register, or a part of it.</param>
    /// <returns>The table with these columns alone.</returns>
    public ReportGrid Of(ReportTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return Shown.Count == table.Columns.Count
            ? new ReportGrid(table.Columns, table.Rows)
            : new ReportGrid([.. Shown.Select(index => table.Columns[index])], new ShownRows(table.Rows, [.. Shown]));
    }
}
