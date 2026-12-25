using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// The check every converted file passes before it becomes a document's, wherever it was made: a program on this server and
/// a processing service are trusted alike, which is not at all.
/// </summary>
internal static class ConvertedPdf
{
    /// <summary>
    /// Whether the strict reader, which the signatures of a PDF are checked with, reads a file of an acceptable size.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsReadable(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length > DocumentFileRules.MaxDocumentSize || !pdf.AsSpan().StartsWith("%PDF-"u8))
        {
            return false;
        }

        try
        {
            PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).CheckObjects();
            return true;
        }
        catch (PdfStructureException)
        {
            return false;
        }
    }
}
