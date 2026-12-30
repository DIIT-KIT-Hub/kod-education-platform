namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// An element of the structure of a PDF: a heading, a paragraph, a cell.
/// </summary>
/// <param name="tag">What it is, by the names of PDF (<c>H1</c>, <c>TD</c>).</param>
/// <param name="entries">More entries of its dictionary.</param>
internal sealed class ReportNode(string tag, string entries)
{
    /// <summary>
    /// Gets what it is.
    /// </summary>
    public string Tag => tag;

    /// <summary>
    /// Gets the other entries of its dictionary.
    /// </summary>
    public string Entries => entries;

    /// <summary>
    /// Gets the elements inside it.
    /// </summary>
    public List<ReportNode> Children { get; } = [];

    /// <summary>
    /// Gets its parts on the pages: the index of the page and the number of the part there.
    /// </summary>
    public List<(int Page, int Number)> Parts { get; } = [];

    /// <summary>
    /// Gets or sets the number of its object.
    /// </summary>
    public int Object { get; set; }
}
