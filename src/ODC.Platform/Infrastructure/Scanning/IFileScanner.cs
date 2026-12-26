namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// Looks for malware in uploaded files. An upload path does not call it itself: it calls <see cref="UploadScan"/>, which
/// also decides, audits and counts.
/// </summary>
public interface IFileScanner
{
    /// <summary>
    /// Gets a value indicating whether the operator configured a scanner. Without one nothing is scanned and nothing
    /// is refused.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Scans a file. A scanner that does not answer is an outcome, never an exception.
    /// </summary>
    /// <param name="content">The content, read from its position to the end.</param>
    /// <param name="length">Its declared length in bytes.</param>
    /// <param name="kind">What is uploaded: a constant of the upload path.</param>
    /// <param name="cancellationToken">The cancellation token of the caller (it throws).</param>
    /// <returns>The answer.</returns>
    Task<ScanResult> ScanAsync(Stream content, long length, string kind, CancellationToken cancellationToken);

    /// <summary>
    /// Asks whether the scanner answers (the readiness check).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the caller (it throws).</param>
    /// <returns>Whether it answers; <see langword="true"/> when none is configured.</returns>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asks the scanner for its version and the age of its signatures.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the caller (it throws).</param>
    /// <returns>What it says, or <see langword="null"/> when it does not answer or none is configured.</returns>
    Task<ScannerVersion?> FindVersionAsync(CancellationToken cancellationToken);
}
