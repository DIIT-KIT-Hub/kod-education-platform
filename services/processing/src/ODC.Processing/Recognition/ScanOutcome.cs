using ODC.Processing.Core.Protocol;

namespace ODC.Processing.Recognition;

/// <summary>
/// What became of a scan, with its words when they were read.
/// </summary>
/// <param name="Verdict">What became of it.</param>
/// <param name="Text">The words (<see cref="ScanVerdict.Read"/> only).</param>
internal sealed record ScanOutcome(ScanVerdict Verdict, RecognizedText? Text = null);
