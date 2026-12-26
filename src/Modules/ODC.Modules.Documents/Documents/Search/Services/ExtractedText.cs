using ODC.Modules.Documents.Documents.Search.Domain;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// What the extraction made of a file.
/// </summary>
/// <param name="State">The state.</param>
/// <param name="Text">The text, when there is one.</param>
/// <param name="IsTruncated">Whether the file holds more.</param>
/// <param name="FailureCode">Why it could not be read.</param>
internal sealed record ExtractedText(DocumentTextState State, string? Text = null, bool IsTruncated = false, string? FailureCode = null)
{
    /// <summary>
    /// Gets the answer about a file without text.
    /// </summary>
    public static ExtractedText NoText { get; } = new(DocumentTextState.NoText);

    /// <summary>
    /// Gets the answer about a file whose type is not read.
    /// </summary>
    public static ExtractedText Unsupported { get; } = new(DocumentTextState.Unsupported);

    /// <summary>
    /// Gets a value indicating whether a PDF has so little text for its pages that they are probably pictures.
    /// </summary>
    public bool IsSparse { get; init; }

    /// <summary>
    /// The answer about a file that could not be read.
    /// </summary>
    /// <param name="code">The reason (<see cref="TextFailureCodes"/>).</param>
    /// <returns>The answer.</returns>
    public static ExtractedText Failed(string code) => new(DocumentTextState.Failed, FailureCode: code);
}
