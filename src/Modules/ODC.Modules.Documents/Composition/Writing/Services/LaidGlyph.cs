namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A character ready to be drawn.
/// </summary>
/// <param name="CodePoint">The character.</param>
/// <param name="Number">Its number in the font of the PDF.</param>
/// <param name="Width">Its width in thousandths of the size.</param>
/// <param name="Style">Its style.</param>
internal readonly record struct LaidGlyph(int CodePoint, ushort Number, int Width, TextStyle Style)
{
    /// <summary>
    /// Gets a value indicating whether a line may be stretched and broken at it.
    /// </summary>
    public bool IsSpace => CodePoint == ' ';
}
