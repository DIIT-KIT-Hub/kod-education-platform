namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A signature or a document time-stamp of a finished PDF.
/// </summary>
/// <param name="Range">The bytes it covers.</param>
/// <param name="IsTimeStamp">Whether it is a document time-stamp.</param>
/// <param name="IsDetachedCms">Whether its contents are a detached CMS signature (the only kind the server reads).</param>
internal sealed record PdfMark(PdfByteRange Range, bool IsTimeStamp, bool IsDetachedCms)
{
    /// <summary>
    /// Gets a value indicating whether what the file shows was changed after it.
    /// </summary>
    public bool ChangedLater { get; init; }
}
