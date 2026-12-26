namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The answer about a scan.
/// </summary>
/// <param name="Verdict">What came of it.</param>
/// <param name="Text">Its words, fit to be kept and searched; empty when there are none.</param>
/// <param name="IsTruncated">Whether the scan holds more.</param>
internal sealed record RecognitionAnswer(RecognitionVerdict Verdict, string Text = "", bool IsTruncated = false);
