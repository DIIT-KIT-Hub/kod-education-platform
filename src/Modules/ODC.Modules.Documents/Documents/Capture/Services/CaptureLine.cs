namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// A line of a text in two copies of the same length, so a place in the one is the same place in the other.
/// </summary>
/// <param name="Index">Its place among the lines kept.</param>
/// <param name="Text">The line as people read it: one kind of space, hyphen and apostrophe.</param>
/// <param name="Match">The line as the rules read it: capitals, and Latin letters inside a Cyrillic word taken for the
/// Cyrillic ones they look like.</param>
/// <param name="IsTitle">Whether it is among the first lines, where the name of a document stands.</param>
internal sealed record CaptureLine(int Index, string Text, string Match, bool IsTitle);
