using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// What was read of a file.
/// </summary>
/// <param name="State">What became of the reading.</param>
/// <param name="Source">Where the text comes from.</param>
/// <param name="Text">The text, when there is any.</param>
/// <param name="IsTruncated">Whether the file holds more than was read.</param>
/// <param name="Highest">The highest level a value of this text may have.</param>
internal sealed record CaptureReading(
    CaptureState State,
    CaptureSource Source = CaptureSource.FileText,
    CaptureText? Text = null,
    bool IsTruncated = false,
    CaptureLevel Highest = CaptureLevel.Reliable);
