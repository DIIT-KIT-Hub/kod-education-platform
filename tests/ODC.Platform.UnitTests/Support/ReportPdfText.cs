namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// A line of text drawn on a page.
/// </summary>
/// <param name="Text">The characters.</param>
/// <param name="IsBold">Whether it is bold.</param>
/// <param name="Size">Its size.</param>
/// <param name="Left">Where it begins.</param>
/// <param name="Bottom">Where it stands, from the bottom of the page.</param>
internal sealed record ReportPdfText(string Text, bool IsBold, double Size, double Left, double Bottom);
