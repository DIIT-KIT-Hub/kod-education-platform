namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The words read of a scan.
/// </summary>
/// <param name="Text">The text; a form feed (U+000C) stands between two pages. Empty when the scan shows no words.</param>
/// <param name="Pages">How many pages were read.</param>
/// <param name="IsTruncated">Whether the scan holds more: pages beyond the limits, or ones that could not be read.</param>
public sealed record RecognizedText(string Text, int Pages, bool IsTruncated);
