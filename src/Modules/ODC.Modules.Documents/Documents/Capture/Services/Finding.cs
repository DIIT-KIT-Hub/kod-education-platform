using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// A value a rule found, with its place in the text.
/// </summary>
/// <param name="Field">What it is proposed for.</param>
/// <param name="Value">The value in one written form.</param>
/// <param name="Level">How much speaks for it.</param>
/// <param name="Rank">Which of the values of one level comes first: the least.</param>
/// <param name="Reasons">Why.</param>
/// <param name="Line">The line it stands on.</param>
/// <param name="Start">Where it begins on the line.</param>
/// <param name="Length">How long it is there.</param>
internal sealed record Finding(
    CapturedField Field,
    string Value,
    CaptureLevel Level,
    int Rank,
    IReadOnlyList<CaptureReason> Reasons,
    CaptureLine Line,
    int Start,
    int Length)
{
    /// <summary>
    /// Gets the record of the directory the value is.
    /// </summary>
    public Guid? CounterpartyId { get; init; }

    /// <summary>
    /// Gets the document of the organization the value names.
    /// </summary>
    public Guid? DocumentId { get; init; }
}
