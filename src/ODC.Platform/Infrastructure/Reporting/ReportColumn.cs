namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A column of a table.
/// </summary>
/// <param name="Title">The heading, in the language of the reader.</param>
/// <param name="Kind">What its values are.</param>
/// <param name="Weight">How wide it is on paper beside the others (1: as usual for its kind).</param>
/// <param name="IsDetail">Whether a PDF may leave it out when the page has no room for every column: the last ones go first, and
/// the file names them. A workbook and a CSV file always hold every column.</param>
public sealed record ReportColumn(string Title, ReportColumnKind Kind = ReportColumnKind.Text, double Weight = 1, bool IsDetail = false);
