using ODC.Processing.Core.Images;
using ODC.Processing.Core.Workbooks;

namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The sizes both sides of the protocol hold each other to.
/// </summary>
public static class ProcessingLimits
{
    /// <summary>
    /// The largest image: the largest attachment of a conversation.
    /// </summary>
    public const long MaxImageBytes = 25L * 1024 * 1024;

    /// <summary>
    /// The largest document to convert.
    /// </summary>
    public const long MaxDocumentBytes = 25L * 1024 * 1024;

    /// <summary>
    /// The largest PDF: that of a document's file.
    /// </summary>
    public const long MaxPdfBytes = 25L * 1024 * 1024;

    /// <summary>
    /// The largest scan whose words are read: a document's file.
    /// </summary>
    public const long MaxScanBytes = 25L * 1024 * 1024;

    /// <summary>
    /// The most bytes of text (UTF-8) read of one scan: as much as the search keeps of a file.
    /// </summary>
    public const int MaxRecognizedBytes = 1024 * 1024;

    /// <summary>
    /// The largest uploaded table.
    /// </summary>
    public const long MaxTableBytes = TableReader.MaxFileSize;

    /// <summary>
    /// The largest answer with renditions of a kind.
    /// </summary>
    /// <param name="kind">What the image is for.</param>
    /// <returns>The size in bytes.</returns>
    public static long MaxRenditionBytes(ImageKind kind) => RenditionFrame.HeaderLength + (2L * ImagePreset.Of(kind).HardLimit);
}
