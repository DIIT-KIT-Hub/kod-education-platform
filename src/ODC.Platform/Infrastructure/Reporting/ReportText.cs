namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A paragraph of plain text.
/// </summary>
/// <param name="Text">The text.</param>
/// <param name="IsMuted">Whether it is an explanation (smaller and grey).</param>
public sealed record ReportText(string Text, bool IsMuted = false) : ReportBlock;
