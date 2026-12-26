using ODC.Modules.Documents.Documents.Search.Domain;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Tells which files show their words only as a picture.
/// </summary>
internal static class Scans
{
    /// <summary>
    /// The images a document may be.
    /// </summary>
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png" };

    /// <summary>
    /// Whether the words of a file are to be recognized: an image, or a PDF without text or with next to none. One that is
    /// encrypted or damaged is no scan: its failure stands.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="extracted">What was read of it.</param>
    /// <returns>Whether they are.</returns>
    public static bool IsScan(string fileName, ExtractedText extracted)
    {
        ArgumentNullException.ThrowIfNull(extracted);
        var extension = Path.GetExtension(fileName);
        return extracted.State switch
        {
            DocumentTextState.Unsupported => Images.Contains(extension),
            DocumentTextState.NoText => extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase),
            _ => extracted.IsSparse,
        };
    }
}
