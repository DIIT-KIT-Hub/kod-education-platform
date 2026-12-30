namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A column of a table.
/// </summary>
/// <param name="Title">The heading, in the language of the reader.</param>
/// <param name="Kind">What its values are.</param>
/// <param name="Weight">How wide it is on paper beside the others (1: as usual for its kind).</param>
public sealed record ReportColumn(string Title, ReportColumnKind Kind = ReportColumnKind.Text, double Weight = 1);
