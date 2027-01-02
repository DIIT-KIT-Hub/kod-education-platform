namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The words read of a scan, or of a part of it.
/// </summary>
/// <param name="Text">The text, a form feed between the pages.</param>
/// <param name="Pages">How many pages were read.</param>
/// <param name="IsTruncated">Whether something of the pages this answer covers was left out: a page that could not be read, or
/// more text than an answer holds. Pages after them say nothing here: <paramref name="NextPage"/> tells of those.</param>
/// <param name="NextPage">The page to go on with in another request, or 0 when the scan has none left (or the text is full).</param>
public sealed record RecognizedText(string Text, int Pages, bool IsTruncated, int NextPage = 0);
