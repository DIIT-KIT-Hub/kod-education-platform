namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The answer about a scan.
/// </summary>
/// <param name="Verdict">What came of it.</param>
/// <param name="Text">Its words, fit to be kept and searched; empty when there are none.</param>
/// <param name="IsTruncated">Whether something of the pages the answer covers was left out.</param>
/// <param name="NextPage">The page another request goes on with, or 0 when nothing is left to ask for.</param>
internal sealed record RecognitionAnswer(RecognitionVerdict Verdict, string Text = "", bool IsTruncated = false, int NextPage = 0);
