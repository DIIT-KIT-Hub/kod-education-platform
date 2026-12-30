namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Lines that stand in a column beside others: a cell of a table, a fact, a paragraph that takes the whole width.
/// </summary>
/// <param name="Left">Where the column begins, from the left side of the page.</param>
/// <param name="Lines">The lines.</param>
internal sealed record ReportCell(double Left, IReadOnlyList<ReportLine> Lines)
{
    /// <summary>
    /// Gets the height of the lines.
    /// </summary>
    public double Height { get; } = HeightOf(Lines);

    /// <summary>
    /// The height of lines without the space above the first one.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The height in points.</returns>
    public static double HeightOf(IReadOnlyList<ReportLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Count == 0 ? 0 : lines.Sum(static l => l.Before + l.Line.Height) - lines[0].Before;
    }
}
