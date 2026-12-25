namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A font a PDF is written with. Measures are in thousandths of the size of the text.
/// </summary>
internal interface IPdfFont
{
    /// <summary>
    /// Gets the name the PDF gives it.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets a value indicating whether it is a bold one.
    /// </summary>
    bool IsBold { get; }

    /// <summary>
    /// Gets how high the letters reach.
    /// </summary>
    int Ascent { get; }

    /// <summary>
    /// Gets how low the letters reach (below zero).
    /// </summary>
    int Descent { get; }

    /// <summary>
    /// Gets the height of a capital letter.
    /// </summary>
    int CapHeight { get; }

    /// <summary>
    /// Gets the box every letter fits in: left, bottom, right, top.
    /// </summary>
    IReadOnlyList<int> Box { get; }

    /// <summary>
    /// Gets the program of the font (TrueType), embedded whole.
    /// </summary>
    ReadOnlyMemory<byte> Program { get; }

    /// <summary>
    /// The glyph of a character.
    /// </summary>
    /// <param name="codePoint">The character.</param>
    /// <returns>The number of the glyph, zero when the font has none.</returns>
    ushort GlyphOf(int codePoint);

    /// <summary>
    /// The width of a glyph.
    /// </summary>
    /// <param name="glyph">The number of the glyph.</param>
    /// <returns>The width.</returns>
    int WidthOf(ushort glyph);
}
