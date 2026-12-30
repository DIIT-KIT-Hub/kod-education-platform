namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A heading of a section; it never stays alone at the bottom of a page.
/// </summary>
/// <param name="Text">The text.</param>
public sealed record ReportHeading(string Text) : ReportBlock;
