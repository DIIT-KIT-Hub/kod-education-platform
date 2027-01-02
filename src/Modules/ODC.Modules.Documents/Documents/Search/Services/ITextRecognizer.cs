namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Recognizes the words of scans.
/// </summary>
internal interface ITextRecognizer
{
    /// <summary>
    /// Asks whether anybody answers now, before a scan is spent on it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether somebody does.</returns>
    Task<bool> IsReadyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads the words of a scan, or of its next part: the service reads as many pages in one request as its own limits
    /// allow and says where to go on (<see cref="RecognitionAnswer.NextPage"/>).
    /// </summary>
    /// <param name="content">A PDF or an image, at its start (owned by the caller).</param>
    /// <param name="length">Its length.</param>
    /// <param name="firstPage">The page to begin with, from 1.</param>
    /// <param name="maxPages">How many pages are enough.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer; only the caller giving up throws.</returns>
    Task<RecognitionAnswer> RecognizeAsync(Stream content, long length, int firstPage, int maxPages, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the first pages of a scan for a person who waits, with the lines kept.
    /// </summary>
    /// <param name="content">A PDF or an image, at its start (owned by the caller).</param>
    /// <param name="length">Its length.</param>
    /// <param name="maxPages">How many pages are enough.</param>
    /// <param name="timeLimit">How long the person waits.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer; only the caller giving up throws.</returns>
    Task<RecognitionAnswer> RecognizeLinesAsync(Stream content, long length, int maxPages, TimeSpan timeLimit, CancellationToken cancellationToken);
}
