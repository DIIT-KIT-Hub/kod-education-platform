namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A table inside a sheet; its heading is repeated on every page.
/// </summary>
/// <param name="Columns">The columns.</param>
/// <param name="Rows">The rows (<see cref="ReportTable.Rows"/>).</param>
public sealed record ReportGrid(IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows) : ReportBlock;
