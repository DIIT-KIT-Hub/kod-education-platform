using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A line of a cell.
/// </summary>
/// <param name="Line">The characters.</param>
/// <param name="Shade">The shade.</param>
/// <param name="Node">The element of the structure it belongs to (none in a file without one, and for what is repeated).</param>
/// <param name="Before">The space above it, left out when it is the first.</param>
internal readonly record struct ReportLine(LaidLine Line, ReportShade Shade, ReportNode? Node, double Before = 0);
