namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A piece of text of one font where a page has it, in points from the lower left corner.
/// </summary>
/// <param name="Page">The page, from one.</param>
/// <param name="IsBold">Whether it is written with the bold font.</param>
/// <param name="Size">The size of the text.</param>
/// <param name="X">Where it begins.</param>
/// <param name="Y">The line it stands on.</param>
/// <param name="Width">Its width.</param>
/// <param name="Text">The characters, a no-break space as a space.</param>
internal sealed record PlacedText(int Page, bool IsBold, double Size, double X, double Y, double Width, string Text)
{
    /// <summary>
    /// Gets the middle of the piece.
    /// </summary>
    public double Middle => X + (Width / 2);
}
