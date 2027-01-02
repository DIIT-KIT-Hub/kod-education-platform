namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Where an element stands in the text of a file, as the file writes it: offsets of its characters.
/// </summary>
/// <param name="start">Where its start tag begins.</param>
/// <param name="contentStart">Where its content begins: just past the start tag.</param>
internal sealed class XadesPlace(int start, int contentStart)
{
    /// <summary>
    /// Gets where the start tag begins.
    /// </summary>
    public int Start { get; } = start;

    /// <summary>
    /// Gets where the content begins.
    /// </summary>
    public int ContentStart { get; } = contentStart;

    /// <summary>
    /// Gets where the content ends: at the end tag. An element written as one empty tag has no content and no such place.
    /// </summary>
    public int ContentEnd { get; private set; } = -1;

    /// <summary>
    /// Gets where the element ends: just past its end tag.
    /// </summary>
    public int End { get; private set; } = contentStart;

    /// <summary>
    /// Gets the elements inside that the layout of the file tells (<see cref="XadesDocument.LayoutOf"/>).
    /// </summary>
    public List<XadesPlace> Children { get; } = [];

    /// <summary>
    /// Records the end tag.
    /// </summary>
    /// <param name="contentEnd">Where it begins.</param>
    /// <param name="end">Where it ends.</param>
    public void Close(int contentEnd, int end)
    {
        ContentEnd = contentEnd;
        End = end;
    }
}
