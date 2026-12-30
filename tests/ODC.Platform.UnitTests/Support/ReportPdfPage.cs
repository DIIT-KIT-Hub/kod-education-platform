namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// A page of a PDF of the report service.
/// </summary>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="Content">The operators of its content.</param>
/// <param name="Texts">The lines of its content.</param>
/// <param name="Foot">The lines of its foot.</param>
internal sealed record ReportPdfPage(double Width, double Height, string Content, IReadOnlyList<ReportPdfText> Texts, IReadOnlyList<string> Foot)
{
    /// <summary>
    /// Gets the lines of the content one after another with spaces between them.
    /// </summary>
    public string Text => string.Join(' ', Texts.Select(static t => t.Text));
}
