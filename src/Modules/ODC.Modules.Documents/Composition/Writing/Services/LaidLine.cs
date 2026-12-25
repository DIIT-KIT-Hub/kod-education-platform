namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A line of a paragraph, broken to its width.
/// </summary>
/// <param name="Glyphs">The characters.</param>
/// <param name="Marker">The mark drawn to the left of the first line of a list item.</param>
/// <param name="Size">The size of the text in points.</param>
/// <param name="Left">How far it stands from the left side of its column.</param>
/// <param name="Room">The width it may take.</param>
/// <param name="Before">The space above it, left out at the top of a page.</param>
/// <param name="Alignment">Where it stands; the last line of a paragraph is never stretched.</param>
/// <param name="KeepWithNext">Whether it may not be the last on a page: the lines of a heading.</param>
internal sealed record LaidLine(IReadOnlyList<LaidGlyph> Glyphs, IReadOnlyList<LaidGlyph> Marker, double Size, double Left, double Room, double Before, TextAlignment Alignment, bool KeepWithNext)
{
    /// <summary>
    /// The height of a line in its size.
    /// </summary>
    public const double Leading = 1.4;

    /// <summary>
    /// Gets the height without the space above.
    /// </summary>
    public double Height => Size * Leading;
}
