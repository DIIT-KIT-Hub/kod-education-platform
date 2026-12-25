using System.Numerics;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The part of the graphics state that decides where text stands (ISO 32000-1 §8.4, §9.3); <c>q</c> keeps a copy of it.
/// </summary>
internal record struct PdfTextState
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PdfTextState"/> struct: the state a page begins with.
    /// </summary>
    public PdfTextState()
    {
    }

    /// <summary>Gets or sets the matrix from the user space to the page.</summary>
    public Matrix3x2 Page { get; set; } = Matrix3x2.Identity;

    /// <summary>Gets or sets the font, or <see langword="null"/> before one is chosen.</summary>
    public PdfTextFont? Font { get; set; }

    /// <summary>Gets or sets the size of the font.</summary>
    public double Size { get; set; }

    /// <summary>Gets or sets the space added after every character.</summary>
    public double CharacterSpacing { get; set; }

    /// <summary>Gets or sets the space added after every space.</summary>
    public double WordSpacing { get; set; }

    /// <summary>Gets or sets the horizontal scaling (1 is the font's own).</summary>
    public double Scale { get; set; } = 1;

    /// <summary>Gets or sets the distance between lines.</summary>
    public double Leading { get; set; }
}
