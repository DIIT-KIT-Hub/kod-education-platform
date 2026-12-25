namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A character a page shows.
/// </summary>
/// <param name="Text">What it stands for, or an empty text when the file does not tell.</param>
/// <param name="Width">How far it moves the pen, in parts of the font's size.</param>
/// <param name="IsWordSpace">Whether the word spacing of the page is added to it.</param>
internal readonly record struct PdfGlyph(string Text, double Width, bool IsWordSpace);
